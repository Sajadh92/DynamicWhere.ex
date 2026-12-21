using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Elastic.Clients.Elasticsearch;
using Elastic.Esql.Extensions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ElasticSpike;

/// <summary>The four roots a case reads, from one store.</summary>
public interface ISource
{
    string Store { get; }
    IQueryable<Product> Products { get; }
    IQueryable<Order> Orders { get; }
    IQueryable<Customer> Customers { get; }
    IQueryable<Employee> Employees { get; }
}

public class SpikeDb : DbContext
{
    public SpikeDb(DbContextOptions<SpikeDb> options) : base(options) { }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Employee> Employees => Set<Employee>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Enums as text, as Elastic holds them, so the oracle compares and sorts them the same way.
        b.Entity<Product>().Property(x => x.Status).HasConversion<string>();
        b.Entity<Order>().Property(x => x.Status).HasConversion<string>();
        b.Entity<Customer>().Property(x => x.Tier).HasConversion<string>();
        b.Entity<Employee>().Property(x => x.Role).HasConversion<string>();
        b.Entity<Product>().Property(x => x.Id).ValueGeneratedNever();
        b.Entity<Order>().Property(x => x.Id).ValueGeneratedNever();
        b.Entity<Customer>().Property(x => x.Id).ValueGeneratedNever();
        b.Entity<Employee>().Property(x => x.Id).ValueGeneratedNever();
    }
}

public sealed class SqliteSource : ISource, IDisposable
{
    private readonly SqliteConnection _connection;
    public SpikeDb Db { get; }

    public SqliteSource()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        // SQLite's LIKE ignores ASCII case, so EF Core's StartsWith and EndsWith would answer as the
        // I-operators do. Make it case-sensitive, as .NET, PostgreSQL and Elastic keyword fields are.
        using (SqliteCommand pragma = _connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA case_sensitive_like = ON;";
            pragma.ExecuteNonQuery();
        }

        Db =new SpikeDb(new DbContextOptionsBuilder<SpikeDb>().UseSqlite(_connection).Options);
        Db.Database.EnsureCreated();
    }

    public string Store => "sqlite";
    public IQueryable<Product> Products => Db.Products.AsNoTracking();
    public IQueryable<Order> Orders => Db.Orders.AsNoTracking();
    public IQueryable<Customer> Customers => Db.Customers.AsNoTracking();
    public IQueryable<Employee> Employees => Db.Employees.AsNoTracking();

    public void Load(SeedData data)
    {
        Db.Products.AddRange(data.Products);
        Db.Orders.AddRange(data.Orders);
        Db.Customers.AddRange(data.Customers);
        Db.Employees.AddRange(data.Employees);
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}

public sealed class ElasticSource : ISource
{
    public const string Url = "http://localhost:9200";

    public ElasticsearchClient Client { get; } = new(new ElasticsearchClientSettings(new Uri(Url)));

    public string Store => "elastic";
    public IQueryable<Product> Products => Client.Esql.CreateQuery<Product>().From("products");
    public IQueryable<Order> Orders => Client.Esql.CreateQuery<Order>().From("orders");
    public IQueryable<Customer> Customers => Client.Esql.CreateQuery<Customer>().From("customers");
    public IQueryable<Employee> Employees => Client.Esql.CreateQuery<Employee>().From("employees");

    private static readonly HttpClient Http = new() { BaseAddress = new Uri(Url), Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>Green or yellow within the wait, or false.</summary>
    public static async Task<bool> WaitHealthyAsync(TimeSpan wait)
    {
        DateTime until = DateTime.UtcNow + wait;
        while (DateTime.UtcNow < until)
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync("/_cluster/health"));
                string status = doc.RootElement.GetProperty("status").GetString() ?? "";
                if (status is "green" or "yellow")
                {
                    return true;
                }
            }
            catch
            {
                // not up yet
            }

            await Task.Delay(2000);
        }

        return false;
    }

    public static async Task<string> VersionAsync()
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync("/"));
        return doc.RootElement.GetProperty("version").GetProperty("number").GetString() ?? "?";
    }

    // Explicit mappings: keyword for exact strings, one text field with a .keyword subfield,
    // date, numeric and boolean.
    private static readonly Dictionary<string, object> Mappings = new()
    {
        ["products"] = new Dictionary<string, object>
        {
            ["id"] = new { type = "integer" },
            ["name"] = new { type = "keyword" },
            ["description"] = new { type = "text", fields = new { keyword = new { type = "keyword", ignore_above = 256 } } },
            ["category"] = new { type = "keyword" },
            ["price"] = new { type = "double" },
            ["stock"] = new { type = "integer" },
            ["isActive"] = new { type = "boolean" },
            ["createdAt"] = new { type = "date" },
            ["status"] = new { type = "keyword" },
            ["discountPrice"] = new { type = "double" },
        },
        ["orders"] = new Dictionary<string, object>
        {
            ["id"] = new { type = "integer" },
            ["orderNumber"] = new { type = "keyword" },
            ["customerId"] = new { type = "integer" },
            ["totalAmount"] = new { type = "double" },
            ["quantity"] = new { type = "integer" },
            ["isPaid"] = new { type = "boolean" },
            ["orderDate"] = new { type = "date" },
            ["status"] = new { type = "keyword" },
            ["shippedAt"] = new { type = "date" },
        },
        ["customers"] = new Dictionary<string, object>
        {
            ["id"] = new { type = "integer" },
            ["firstName"] = new { type = "keyword" },
            ["lastName"] = new { type = "keyword" },
            ["email"] = new { type = "keyword" },
            ["city"] = new { type = "keyword" },
            ["age"] = new { type = "integer" },
            ["isActive"] = new { type = "boolean" },
            ["joinedAt"] = new { type = "date" },
            ["tier"] = new { type = "keyword" },
            ["phone"] = new { type = "keyword" },
        },
        ["employees"] = new Dictionary<string, object>
        {
            ["id"] = new { type = "integer" },
            ["fullName"] = new { type = "keyword" },
            ["department"] = new { type = "keyword" },
            ["salary"] = new { type = "double" },
            ["level"] = new { type = "integer" },
            ["isRemote"] = new { type = "boolean" },
            ["hiredAt"] = new { type = "date" },
            ["role"] = new { type = "keyword" },
            ["managerId"] = new { type = "integer" },
        },
    };

    /// <summary>The products mapping, so the benchmark index is mapped exactly as the matrix's.</summary>
    public static object ProductMappings => Mappings["products"];

    public static async Task LoadAsync(SeedData data)
    {
        await IndexAsync("products", data.Products, p => p.Id);
        await IndexAsync("orders", data.Orders, o => o.Id);
        await IndexAsync("customers", data.Customers, c => c.Id);
        await IndexAsync("employees", data.Employees, e => e.Id);
        (await Http.PostAsync("/_refresh", null)).EnsureSuccessStatusCode();
    }

    private static async Task IndexAsync<T>(string index, List<T> docs, Func<T, int> id)
    {
        await Http.DeleteAsync($"/{index}");

        var body = new
        {
            settings = new { number_of_shards = 1, number_of_replicas = 0 },
            mappings = new { dynamic = "strict", properties = Mappings[index] }
        };
        (await Http.PutAsJsonAsync($"/{index}", body)).EnsureSuccessStatusCode();

        var bulk = new StringBuilder();
        foreach (T doc in docs)
        {
            bulk.Append("{\"index\":{\"_id\":\"").Append(id(doc)).Append("\"}}\n");
            bulk.Append(JsonSerializer.Serialize(doc)).Append('\n');
        }

        var response = await Http.PostAsync($"/{index}/_bulk",
            new StringContent(bulk.ToString(), Encoding.UTF8, "application/x-ndjson"));
        response.EnsureSuccessStatusCode();
        using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (result.RootElement.GetProperty("errors").GetBoolean())
        {
            throw new InvalidOperationException($"bulk into {index} reported errors");
        }
    }
}
