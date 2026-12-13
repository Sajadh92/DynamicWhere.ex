using DynamicWhere.API;
using DynamicWhere.API.Data;
using DynamicWhere.API.Models;
using DynamicWhere.ex.Optimization.Cache.Config;
using DynamicWhere.ex.Optimization.Cache.Enums;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.AspNetCore;
using DynamicWhere.ex.Policies.EntityFrameworkCore;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Storage;
using DynamicWhere.ex.Policies.Tokens;
using DynamicWhere.ex.Policies.Validation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Swashbuckle.AspNetCore.SwaggerUI;

var builder = WebApplication.CreateBuilder(args);

// --------------------------------------------------
// Configure Services
// --------------------------------------------------

// Configure Npgsql to support dynamic JSON types (Dictionary, etc.)
var dataSourceBuilder = new NpgsqlDataSourceBuilder(
    builder.Configuration.GetConnectionString("DefaultConnection")
);
dataSourceBuilder.EnableDynamicJson();
var dataSource = dataSourceBuilder.Build();

// Add DbContext with PostgreSQL
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(dataSource)
);

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// The policy store lives in the same database on its own context, so its two tables migrate
// independently of the demo schema and a host that wants policies without them can drop this.
// MigrationsAssembly is not optional here: DwPolicyDbContext is declared in a NuGet package, and
// EF Core looks for migrations in the assembly that declares the context. Left alone, the tooling
// refuses to scaffold and the running app finds no migrations to apply.
var policyDbOptions = new DbContextOptionsBuilder<DwPolicyDbContext>()
    .UseNpgsql(dataSource, sql => sql.MigrationsAssembly(PolicyStoreContextFactory.MigrationsAssembly))
    .Options;

builder.Services.AddDbContext<DwPolicyDbContext>(options =>
    options.UseNpgsql(dataSource, sql => sql.MigrationsAssembly(PolicyStoreContextFactory.MigrationsAssembly)));

// The same store instance enforcement reads, registered where MapDwPolicyAdmin looks for it: the
// endpoints resolve it from the request's services, so a store handed only to DwPolicy.Configure
// leaves GET /rules answering 501 while the rules it cannot list are being enforced on every query.
// A new context per read, because the provider's background timer reads the store too.
// The resolver is what lets UpsertAsync refuse a rule aimed at a sealed field; it is read lazily
// because the options are not configured until after the host is built.
builder.Services.AddSingleton(_ => new EfPolicyStore(
    () => new DwPolicyDbContext(policyDbOptions),
    name => DwPolicy.Options.Entities.Resolve(name)));

builder.Services.AddSingleton<IDwPolicyStore>(sp => sp.GetRequiredService<EfPolicyStore>());
builder.Services.AddSingleton<IDwPolicyWritableStore>(sp => sp.GetRequiredService<EfPolicyStore>());

// A header stands in for whatever a real deployment authenticates with. It is a scheme rather than
// a bare assertion because authorization that fails with no scheme registered cannot challenge: the
// caller would see a 500 where a 401 belongs, and the policy layer would be handed a principal that
// is nobody. It honours the header in Development only; see DemoAdminAuthentication.
builder.Services
    .AddAuthentication(DemoAdminAuthentication.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoAdminAuthentication>(
        DemoAdminAuthentication.SchemeName, configureOptions: null);

// MapDwPolicyAdmin refuses to mount without both of these by name — there is deliberately no
// default, because POST /rules changes what every caller may see. A deployment names its own role
// or scope here; the shape is the same.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("DwPolicyRead", policy => policy.RequireRole(DemoAdminAuthentication.Role));
    options.AddPolicy("DwPolicyWrite", policy => policy.RequireRole(DemoAdminAuthentication.Role));
});

// Configure DynamicWhere cache
ConfigureDynamicWhereCache(builder.Configuration);

// Add controllers and JSON options
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Handle reference loops and ignore null values
        options.JsonSerializerOptions.ReferenceHandler =
            System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;

        // Include null values during serialization so explicitly selected
        // nullable fields (e.g. DateTime?, TimeOnly?) appear as null in the output.
        options.JsonSerializerOptions.DefaultIgnoreCondition =
            System.Text.Json.Serialization.JsonIgnoreCondition.Never;

        // Allow serialization of Infinity and NaN values
        options.JsonSerializerOptions.NumberHandling =
            System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals;
    });

// Swagger / OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "DynamicWhere.API",
        Version = "v1", // keep this a simple doc name like v1
        Description = "API for testing DynamicWhere package with cache management",
        Contact = new Microsoft.OpenApi.Models.OpenApiContact
        {
            Name = "DynamicWhere API",
            Url = new Uri("https://github.com/Sajadh92/DynamicWhere.ex")
        }
    });

    c.EnableAnnotations();

    //XML comments (optional)
    var xml = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xml);
    if (File.Exists(xmlPath))
        c.IncludeXmlComments(xmlPath);
});

var app = builder.Build();

// --------------------------------------------------
// Database Initialization
// --------------------------------------------------
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<AppDbContext>();

        // Apply pending migrations
        await context.Database.MigrateAsync();

        // Seed initial data
        await DataSeeder.SeedDataAsync(context);

        // The two policy tables, on their own migration history.
        var policyContext = services.GetRequiredService<DwPolicyDbContext>();
        await policyContext.Database.MigrateAsync();

        await ConfigureDynamicWherePoliciesAsync(
            services.GetRequiredService<EfPolicyStore>(),
            services.GetRequiredService<ILogger<Program>>());

        // The admin demo controller opens its own short-lived contexts rather than sharing a scoped
        // one, because the store is also read by the provider's background refresh timer.
        DynamicWhere.API.Controllers.PolicyAdminController.UseConnection(
            builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while migrating or seeding the database.");
        throw;
    }
}

// --------------------------------------------------
// Configure HTTP Request Pipeline
// --------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.RoutePrefix = "swagger";
        c.DocumentTitle = "DynamicWhere API Documentation";
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "DynamicWhere.API v1");

        c.DisplayRequestDuration();
        c.DocExpansion(DocExpansion.None);
    });
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// Drains whatever a request recorded against its context to the configured sink, once, at the end
// of the request. Without it the audit entries are built and never written.
app.UseDwPolicyAudit();

app.MapControllers();

// The package's own administrative surface: schema, rules, explain, simulate, health. It refuses to
// map without both policy names, which is why they are registered above rather than defaulted here.
app.MapDwPolicyAdmin(options =>
{
    options.RoutePrefix = "/dw-policies";
    options.ReadPolicy = "DwPolicyRead";
    options.WritePolicy = "DwPolicyWrite";
    options.Claims.Purpose = "admin";
});

app.Run();

// Deliberately not AllowAnonymousAccess on MapDwPolicyAdmin. That escape hatch exists for a
// deployment where something in front of the application authorizes, and using it in a sample would
// teach the wrong shape for an endpoint that rewrites what every caller may see.

// --------------------------------------------------
// Helper: DynamicWhere policy configuration
// --------------------------------------------------

// Called once, at startup. DwPolicy.Configure refuses a second call: the tier is read by every
// request thread without synchronization, and a posture that can change mid-flight is one that can
// be relaxed by a code path nobody expected to be security-relevant.
static async Task ConfigureDynamicWherePoliciesAsync(EfPolicyStore store, ILogger logger)
{
    if (DwPolicy.IsConfigured)
    {
        return;
    }

    var options = new DwPolicyOptions
    {
        // Convenience rather than Strict so the demo can show getQueryString and the generated SQL.
        // Strict would throw on both — see design section 7.5.
        Tier = DwTier.Convenience,

        // Salt for MaskStrategy.Hash. A real deployment keeps this out of source, and the library
        // refuses anything under sixteen characters, because a salt that can be brute-forced
        // offline puts every digest back within reach.
        HashSalt = "dynamicwhere-demo-salt",

        // Where MaskStrategy.Tokenize keeps its mapping. In memory here because the demo is one
        // process and its database is rebuilt anyway; a deployment that compares a tokenized column
        // across restarts wants RedisTokenVault or EfTokenVault instead, or every restart reissues
        // every token.
        TokenVault = new InMemoryTokenVault(),

        // A store that cannot be reached serves the last good snapshot rather than failing the
        // request, bounded by MaxSnapshotAge below.
        StoreFailure = StoreFailureMode.LastKnownGood,
        MaxSnapshotAge = TimeSpan.FromMinutes(15),
        RefreshInterval = TimeSpan.FromSeconds(30),
    };

    // Lower than the 1000 default so the budget is reachable in a demo. [DwCost(10)] on Salary
    // means forty-five conditions naming it come to 450 and are refused, while an ordinary query
    // naming a handful of fields costs single digits.
    options.Caps.MaxQueryCost = 400;

    options.Entities.Expose<Employee>("Employee");

    // The two 3.5.0 row types, read through the same administrative surface: /schema reports
    // refusesSelects for the card, and /simulate shows the queue's tiebreak after a caller's orders.
    options.Entities
        .Expose<EmployeeCardRow>("EmployeeCard")
        .Expose<EmployeeQueueRow>("EmployeeQueue")
        .Expose<EmployeeDirectoryRow>("EmployeeDirectory");

    // Contradictions in the model, reported rather than thrown, so every one shows up in a single
    // run instead of one per restart. The Email/[DwNoOrder] pairing on Employee exists because this
    // check names it: a masked field that can still be sorted on ranks the real values.
    // Passed the options as well as the types: one check needs both halves. A [DwMask] that hashes
    // is only as good as the salt this deployment supplies, and no attribute can carry a salt.
    PolicyModelReport report = DwPolicy.ValidateModel(
        options,
        typeof(Employee),
        typeof(EmployeeCardRow),
        typeof(EmployeeQueueRow),
        typeof(EmployeeDirectoryRow));

    foreach (string warning in report.Warnings)
    {
        logger.LogWarning("Policy model: {Warning}", warning);
    }

    if (report.Errors.Count > 0)
    {
        foreach (string error in report.Errors)
        {
            logger.LogError("Policy model: {Error}", error);
        }

        throw new InvalidOperationException(
            "The policy model does not validate. See the errors above.");
    }

    StorePolicyProvider provider = await StorePolicyProvider.CreateAsync(store, options);

    DwPolicy.Configure(options, provider);

    logger.LogInformation(
        "DynamicWhere policies configured. Store version {Version}.", provider.Version);
}

// --------------------------------------------------
// Helper: DynamicWhere Cache Configuration
// --------------------------------------------------
static void ConfigureDynamicWhereCache(IConfiguration configuration)
{
    var environment = configuration["ASPNETCORE_ENVIRONMENT"] ?? "Production";

    var maxCacheSize = configuration.GetValue<int?>("DynamicWhere:Cache:MaxCacheSize");
    var evictionStrategy = configuration.GetValue<string?>("DynamicWhere:Cache:EvictionStrategy");

    if (maxCacheSize.HasValue || !string.IsNullOrEmpty(evictionStrategy))
    {
        // Custom configuration from appsettings
        CacheExpose.Configure(options =>
        {
            if (maxCacheSize.HasValue)
                options.MaxCacheSize = maxCacheSize.Value;

            if (!string.IsNullOrEmpty(evictionStrategy))
            {
                options.EvictionStrategy =
                    Enum.TryParse<CacheEvictionStrategy>(evictionStrategy, true, out var strategy)
                        ? strategy
                        : CacheEvictionStrategy.LRU;
            }
        });
    }
    else
    {
        // Environment-based defaults
        CacheExpose.Configure(environment switch
        {
            "Development" => CacheOptions.ForDevelopment(),
            "Production" => CacheOptions.ForHighMemoryEnvironment(),
            _ => CacheOptions.ForHighMemoryEnvironment()
        });
    }
}
