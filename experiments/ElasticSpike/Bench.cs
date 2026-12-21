using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Source;
using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.Aggregations;
using Elastic.Clients.Elasticsearch.Core.Search;
using Elastic.Clients.Elasticsearch.Esql;
using Elastic.Esql.Extensions;
using Dsl = Elastic.Clients.Elasticsearch.QueryDsl;

namespace ElasticSpike;

/// <summary>
/// `dotnet run -c Release -- bench`: the same top-20 rows three ways over a 200,000-document index:
/// (a) a DynamicWhere request run through LINQ to ES|QL, (b) the ES|QL text that provider renders, sent as
/// a string, (c) hand-written Query DSL through SearchAsync. Relative numbers only: one node, one laptop.
/// </summary>
public static class Bench
{
    public const string Index = "bench-products";
    public const int Docs = 200_000;
    private const int BulkBatch = 10_000;
    private const int Warmup = 20, Measured = 200;
    private const int BuildWarmup = 100, BuildIterations = 1_000;
    private const int Top = 20;
    private const int DeepFrom = 10_000;

    private static readonly HttpClient Http = new() { BaseAddress = new Uri(ElasticSource.Url), Timeout = TimeSpan.FromMinutes(5) };
    private static readonly ElasticsearchClient Client = new ElasticSource().Client;

    private static IQueryable<Product> Root() => Client.Esql.CreateQuery<Product>().From(Index);

    /// <summary>One scenario: the library request for (a) and (b), the DSL request for (c).</summary>
    private sealed record Scenario(
        string Name,
        Func<IQueryable<Product>, IQueryable> Library,
        Func<SearchRequest> Dsl,
        bool Grouped = false,
        bool Ordered = true,
        bool SameRowsExpected = true)
    {
        public List<string> Notes { get; } = new();
    }

    public sealed class PathResult
    {
        public string Path { get; set; } = "";
        public double MedianMs { get; set; }
        public double P95Ms { get; set; }
        public double? TookMedianMs { get; set; }
        public int Rows { get; set; }
        public string? Error { get; set; }
    }

    public sealed class ScenarioResult
    {
        public string Scenario { get; set; } = "";
        public string? Esql { get; set; }
        public List<PathResult> Paths { get; set; } = new();
        public double BuildMeanUs { get; set; }
        public double BuildP95Us { get; set; }
        public string Verification { get; set; } = "";
        public List<string> Notes { get; set; } = new();
    }

    // ---------------------------------------------------------------- request helpers (as in Cases)

    private static Condition C(string field, DataType type, Operator op, params object[] values) =>
        new() { Sort = 1, Field = field, DataType = type, Operator = op, Values = values.ToList() };

    private static ConditionGroup G(Connector connector, params Condition[] conditions)
    {
        for (int i = 0; i < conditions.Length; i++)
        {
            conditions[i].Sort = i + 1;
        }

        return new ConditionGroup { Connector = connector, Conditions = conditions.ToList() };
    }

    private static OrderBy O(int sort, string field, Direction direction = Direction.Ascending) =>
        new() { Sort = sort, Field = field, Direction = direction };

    /// <summary>
    /// Path (a): the library's Filter, then Take(20) from the spike, because the library's Page emits Skip,
    /// which LINQ to ES|QL refuses even for page 1.
    /// </summary>
    private static Func<IQueryable<Product>, IQueryable> Request(ConditionGroup? where, List<OrderBy> orders, List<string>? selects = null) =>
        root => root.Filter(new Filter { ConditionGroup = where, Orders = orders, Selects = selects }).Take(Top);

    private static Dsl.Query Term(string field, FieldValue value) => new() { Term = new Dsl.TermQuery { Field = field, Value = value } };
    private static Dsl.Query Range(string field, double? gte = null, double? lte = null, double? gt = null) =>
        new() { Range = new Dsl.NumberRangeQuery { Field = field, Gte = gte, Lte = lte, Gt = gt } };
    private static Dsl.Query Bool(params Dsl.Query[] filters) => new() { Bool = new Dsl.BoolQuery { Filter = filters.ToList() } };
    private static SortOptions Sort(string field, SortOrder order = SortOrder.Asc) => new() { Field = new FieldSort { Field = field, Order = order } };

    private static SearchRequest Search(Dsl.Query? query, params SortOptions[] sort) => new(Index)
    {
        Query = query,
        Sort = sort.ToList(),
        Size = Top,
        // Off, so a repeated request is answered by the engine each time, as ES|QL is.
        RequestCache = false,
    };

    // ---------------------------------------------------------------- entry

    public static async Task RunAsync(string resultsDir)
    {
        if (!await ElasticSource.WaitHealthyAsync(TimeSpan.FromSeconds(90)))
        {
            Console.WriteLine("Elastic not reachable: the benchmark needs the server.");
            return;
        }

        string server = await ElasticSource.VersionAsync();
        List<Product> data = Generate();
        await SeedAsync(data);

        List<OrderBy> byId = new() { O(1, "Id") };
        Dsl.Query lampWildcard = new() { Wildcard = new Dsl.WildcardQuery { Field = "name", Value = "*Lamp*" } };

        var scenarios = new List<Scenario>
        {
            new("Keyword equality (category = Home)",
                Request(G(Connector.And, C("Category", DataType.Text, Operator.Equal, "Home")), byId),
                () => Search(Bool(Term("category", "Home")), Sort("id"))),
            new("Numeric range (price 100..200)",
                Request(G(Connector.And, C("Price", DataType.Number, Operator.Between, "100", "200")), byId),
                () => Search(Bool(Range("price", gte: 100, lte: 200)), Sort("id"))),
            new("Equality AND range AND bool",
                Request(G(Connector.And,
                    C("Category", DataType.Text, Operator.Equal, "Home"),
                    C("Price", DataType.Number, Operator.Between, "100", "200"),
                    C("IsActive", DataType.Boolean, Operator.Equal, true)), byId),
                () => Search(Bool(Term("category", "Home"), Range("price", gte: 100, lte: 200), Term("isActive", true)), Sort("id"))),
            new("Contains on keyword (name *Lamp*)",
                Request(G(Connector.And, C("Name", DataType.Text, Operator.Contains, "Lamp")), byId),
                () => Search(Bool(lampWildcard), Sort("id"))),
            new("Same word on text field (description: LIKE vs match)",
                Request(G(Connector.And, C("Description", DataType.Text, Operator.Contains, "wireless")), byId),
                // match is what a text field is for: scored by relevance, so no sort.
                () => Search(new Dsl.Query { Match = new Dsl.MatchQuery { Field = "description", Query = "wireless" } }),
                SameRowsExpected: false),
            new("Case-insensitive contains (name ~ lamp)",
                Request(G(Connector.And, C("Name", DataType.Text, Operator.IContains, "lamp")), byId),
                () => Search(Bool(new Dsl.Query { Wildcard = new Dsl.WildcardQuery { Field = "name", Value = "*lamp*", CaseInsensitive = true } }), Sort("id"))),
            new("Sort by price desc top 20, projected (id, name, price)",
                Request(null, new List<OrderBy> { O(1, "Price", Direction.Descending), O(2, "Id") }, new List<string> { "Id", "Name", "Price" }),
                () =>
                {
                    SearchRequest r = Search(null, Sort("price", SortOrder.Desc), Sort("id"));
                    r.Source = new SourceConfig(new Elastic.Clients.Elasticsearch.Core.Search.SourceFilter { Includes = Fields.FromStrings(new[] { "id", "name", "price" }) });
                    return r;
                }),
            new("Group by category: count, avg price",
                root => root.Group(new GroupBy
                {
                    Fields = new List<string> { "Category" },
                    AggregateBy = new List<AggregateBy>
                    {
                        new() { Alias = "Cnt", Aggregator = Aggregator.Count },
                        new() { Field = "Price", Alias = "Avg", Aggregator = Aggregator.Average },
                    }
                }),
                () => new SearchRequest(Index)
                {
                    Size = 0,
                    RequestCache = false,
                    Aggregations = new Dictionary<string, Aggregation>
                    {
                        ["by"] = new()
                        {
                            Terms = new TermsAggregation { Field = "category", Size = 50 },
                            Aggregations = new Dictionary<string, Aggregation> { ["avg"] = new() { Avg = new AverageAggregation { Field = "price" } } }
                        }
                    }
                },
                Grouped: true, Ordered: false),
        };

        // Deep page: rows 10,001-10,020 by price. Neither ES|QL nor the library can skip, so (a) and (b) seek
        // past the 10,000th row's (price, id), and (c) uses search_after with the same key.
        (double cutPrice, int cutId) = await CursorAtAsync(DeepFrom);
        string p = cutPrice.ToString("R", CultureInfo.InvariantCulture);
        ConditionGroup after = G(Connector.Or, C("Price", DataType.Number, Operator.GreaterThan, p));
        after.SubConditionGroups.Add(G(Connector.And,
            C("Price", DataType.Number, Operator.Equal, p),
            C("Id", DataType.Number, Operator.GreaterThan, cutId.ToString(CultureInfo.InvariantCulture))));
        var deep = new Scenario("Deep page: rows 10,001-10,020 by price (keyset / search_after)",
            Request(after, new List<OrderBy> { O(1, "Price"), O(2, "Id") }),
            () =>
            {
                SearchRequest r = Search(null, Sort("price"), Sort("id"));
                r.SearchAfter = new List<FieldValue> { cutPrice, cutId };
                return r;
            });
        deep.Notes.Add($"cursor (price {p}, id {cutId}) read once with a size-10,000 DSL search; not timed");
        deep.Notes.AddRange(await DeepPageProbesAsync());
        List<string> expectedDeep = data.OrderBy(x => x.Price).ThenBy(x => x.Id).Skip(DeepFrom).Take(Top).Select(x => x.Id.ToString(CultureInfo.InvariantCulture)).ToList();
        scenarios.Add(deep);

        var results = new List<ScenarioResult>();
        foreach (Scenario s in scenarios)
        {
            Console.WriteLine($"  {s.Name}");
            ScenarioResult r = await RunScenarioAsync(s);
            if (s == deep)
            {
                List<string>? got = LastKeys.GetValueOrDefault("a");
                r.Verification += got is not null && got.SequenceEqual(expectedDeep)
                    ? "; (a) equals rows 10,001-10,020 of the generated data sorted in memory"
                    : "; (a) DIFFERS from rows 10,001-10,020 of the generated data sorted in memory";
            }

            if (!s.SameRowsExpected)
            {
                r.Notes.AddRange(await TextTotalsAsync());
            }

            results.Add(r);
        }

        Write(results, resultsDir, server);
    }

    // ---------------------------------------------------------------- data

    /// <summary>Products shaped as the matrix's seed, 200,000 of them, from their own fixed seed.</summary>
    private static List<Product> Generate()
    {
        string[] adjectives = ["Smart", "Classic", "Ultra", "Eco", "Pro", "Mini", "Super", "Vintage"];
        string[] nouns = ["Lamp", "Chair", "Phone", "Watch", "Kettle", "Desk", "Camera", "Speaker"];
        string[] categories = ["Electronics", "Home", "Office", "Outdoor", "Toys"];
        string[] words = ["durable", "wireless", "compact", "premium", "budget", "steel", "wooden", "portable"];
        var start = new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var r = new Random(20261222);

        string Cased(string s) => r.Next(0, 4) switch { 0 => s.ToUpperInvariant(), 1 => s.ToLowerInvariant(), _ => s };

        var list = new List<Product>(Docs);
        for (int i = 1; i <= Docs; i++)
        {
            double price = Math.Round(1 + r.NextDouble() * 999, 2);
            list.Add(new Product
            {
                Id = i,
                Name = Cased($"{adjectives[r.Next(adjectives.Length)]} {i:D6} {nouns[r.Next(nouns.Length)]}"),
                Description = $"A {words[r.Next(words.Length)]} and {words[r.Next(words.Length)]} item number {i}",
                Category = categories[r.Next(categories.Length)],
                Price = price,
                Stock = r.Next(0, 200),
                IsActive = r.Next(0, 3) != 0,
                CreatedAt = start.AddDays(r.Next(0, 1095)).AddSeconds(r.Next(0, 86400)),
                Status = (ProductStatus)r.Next(0, 3),
                DiscountPrice = r.Next(0, 3) == 0 ? Math.Round(price * 0.8, 2) : null,
            });
        }

        return list;
    }

    private static async Task SeedAsync(List<Product> data)
    {
        HttpResponseMessage count = await Http.GetAsync($"/{Index}/_count");
        if (count.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(await count.Content.ReadAsStringAsync());
            if (doc.RootElement.GetProperty("count").GetInt64() == Docs)
            {
                Console.WriteLine($"{Index} already holds {Docs:N0} documents: not reseeded");
                return;
            }
        }

        await Http.DeleteAsync($"/{Index}");
        var body = new
        {
            settings = new { number_of_shards = 1, number_of_replicas = 0, refresh_interval = "-1" },
            mappings = new { dynamic = "strict", properties = ElasticSource.ProductMappings }
        };
        (await Http.PutAsJsonAsync($"/{Index}", body)).EnsureSuccessStatusCode();

        var watch = Stopwatch.StartNew();
        for (int from = 0; from < data.Count; from += BulkBatch)
        {
            var bulk = new StringBuilder();
            foreach (Product doc in data.Skip(from).Take(BulkBatch))
            {
                bulk.Append("{\"index\":{\"_id\":\"").Append(doc.Id).Append("\"}}\n");
                bulk.Append(JsonSerializer.Serialize(doc)).Append('\n');
            }

            HttpResponseMessage response = await Http.PostAsync($"/{Index}/_bulk",
                new StringContent(bulk.ToString(), Encoding.UTF8, "application/x-ndjson"));
            response.EnsureSuccessStatusCode();
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (result.RootElement.GetProperty("errors").GetBoolean())
            {
                throw new InvalidOperationException($"bulk into {Index} reported errors at batch {from}");
            }
        }

        (await Http.PutAsJsonAsync($"/{Index}/_settings", new { index = new { refresh_interval = "1s", number_of_replicas = 0 } })).EnsureSuccessStatusCode();
        (await Http.PostAsync($"/{Index}/_refresh", null)).EnsureSuccessStatusCode();
        Console.WriteLine($"{Index} seeded with {Docs:N0} documents in {watch.Elapsed.TotalSeconds:0.0}s and refreshed");
    }

    // ---------------------------------------------------------------- one scenario

    private static readonly Dictionary<string, List<string>> LastKeys = new();

    private static async Task<ScenarioResult> RunScenarioAsync(Scenario s)
    {
        var result = new ScenarioResult { Scenario = s.Name };
        string? esql = null;
        try
        {
            esql = Runner.ToEsql(s.Library(Root()));
            result.Esql = esql;
        }
        catch (Exception ex)
        {
            result.Notes.Add("(a)/(b) cannot render: " + ex.GetBaseException().Message);
        }

        LastKeys.Clear();
        var paths = new List<(string Key, string Label, Func<Task<(List<string> Keys, double? Took)>> Run)>
        {
            ("a", "(a) DynamicWhere over LINQ to ES|QL", () => Task.FromResult((Keys(Enumerate(s.Library(Root())), s.Grouped), (double?)null))),
        };
        if (esql is not null)
        {
            paths.Add(("b", "(b) raw ES|QL string", () => RunEsqlAsync(esql, s.Grouped)));
        }

        paths.Add(("c", "(c) native Query DSL", () => RunDslAsync(s.Dsl(), s.Grouped)));

        foreach ((string key, string label, Func<Task<(List<string> Keys, double? Took)>> run) in paths)
        {
            var pr = new PathResult { Path = label };
            try
            {
                (List<string> keys, _) = await run();
                LastKeys[key] = keys;
                pr.Rows = keys.Count;
                for (int i = 0; i < Warmup; i++)
                {
                    await run();
                }

                var times = new List<double>(Measured);
                var tooks = new List<double>();
                for (int i = 0; i < Measured; i++)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    (_, double? took) = await run();
                    times.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                    if (took is not null)
                    {
                        tooks.Add(took.Value);
                    }
                }

                pr.MedianMs = Percentile(times, 50);
                pr.P95Ms = Percentile(times, 95);
                pr.TookMedianMs = tooks.Count > 0 ? Percentile(tooks, 50) : null;
            }
            catch (Exception ex)
            {
                pr.Error = ex.GetBaseException().GetType().Name + ": " + ex.GetBaseException().Message;
            }

            result.Paths.Add(pr);
        }

        result.Verification = Verify(s);

        // Client-side cost of (a), no server: build the IQueryable through the library and render it.
        if (esql is not null)
        {
            for (int i = 0; i < BuildWarmup; i++)
            {
                Runner.ToEsql(s.Library(Root()));
            }

            var us = new List<double>(BuildIterations);
            for (int i = 0; i < BuildIterations; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                Runner.ToEsql(s.Library(Root()));
                us.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds * 1000);
            }

            result.BuildMeanUs = us.Average();
            result.BuildP95Us = Percentile(us, 95);
        }

        result.Notes.AddRange(s.Notes);
        return result;
    }

    private static string Verify(Scenario s)
    {
        if (!LastKeys.TryGetValue("a", out List<string>? a))
        {
            return "(a) did not run: nothing to compare";
        }

        var parts = new List<string>();
        foreach (string other in new[] { "b", "c" })
        {
            if (!LastKeys.TryGetValue(other, out List<string>? o))
            {
                parts.Add($"({other}) did not run");
                continue;
            }

            bool same = s.Ordered ? a.SequenceEqual(o) : a.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(o.OrderBy(x => x, StringComparer.Ordinal));
            if (same)
            {
                parts.Add($"({other}) same rows as (a)");
            }
            else if (!s.SameRowsExpected && other == "c")
            {
                parts.Add($"(c) different rows, as expected: {a.Intersect(o).Count()} of {Top} ids shared with (a)");
            }
            else
            {
                parts.Add($"({other}) MISMATCH with (a): first (a) [{string.Join(",", a.Take(5))}] vs ({other}) [{string.Join(",", o.Take(5))}]");
            }
        }

        return string.Join("; ", parts);
    }

    // ---------------------------------------------------------------- the three paths

    private static List<object?> Enumerate(IQueryable q)
    {
        var rows = new List<object?>();
        foreach (object? row in q)
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Row keys: the id, or for a group "category:count:avg".</summary>
    private static List<string> Keys(List<object?> rows, bool grouped) => rows.Select(row =>
    {
        if (row is null)
        {
            return "null";
        }

        object? Get(string name) => row is IDictionary<string, object?> d
            ? d.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).Value
            : row.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetValue(row);

        return grouped
            ? GroupKey(Get("Category")?.ToString(), Convert.ToInt64(Get("Cnt"), CultureInfo.InvariantCulture), Convert.ToDouble(Get("Avg"), CultureInfo.InvariantCulture))
            : Convert.ToString(Get("Id"), CultureInfo.InvariantCulture) ?? "null";
    }).ToList();

    private static string GroupKey(string? category, long count, double avg) =>
        $"{category}:{count}:{avg.ToString("0.00", CultureInfo.InvariantCulture)}";

    private static async Task<(List<string> Keys, double? Took)> RunEsqlAsync(string esql, bool grouped)
    {
        using var response = await Client.Esql.QueryAsync(new EsqlQueryRequest { Query = esql });
        using JsonDocument doc = await JsonDocument.ParseAsync(response.Body);
        JsonElement root = doc.RootElement;
        if (!response.IsValidResponse && !root.TryGetProperty("columns", out _))
        {
            throw new InvalidOperationException("ES|QL error: " + root.GetRawText());
        }

        List<string> columns = root.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()!).ToList();
        int Col(string name) => columns.FindIndex(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));
        var keys = new List<string>();
        foreach (JsonElement row in root.GetProperty("values").EnumerateArray())
        {
            keys.Add(grouped
                ? GroupKey(row[Col("category")].GetString(), row[Col("cnt")].GetInt64(), row[Col("avg")].GetDouble())
                : row[Col("id")].GetRawText());
        }

        double? took = root.TryGetProperty("took", out JsonElement t) ? t.GetDouble() : null;
        return (keys, took);
    }

    private static async Task<(List<string> Keys, double? Took)> RunDslAsync(SearchRequest request, bool grouped)
    {
        SearchResponse<Product> response = await Client.SearchAsync<Product>(request);
        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException("DSL error: " + response.ElasticsearchServerError?.Error?.Reason ?? response.DebugInformation);
        }

        List<string> keys = grouped
            ? response.Aggregations!.GetStringTerms("by")!.Buckets
                .Select(b => GroupKey(b.Key.ToString(), b.DocCount, b.Aggregations!.GetAverage("avg")!.Value ?? double.NaN)).ToList()
            : response.Hits.Select(h => h.Source!.Id.ToString(CultureInfo.InvariantCulture)).ToList();
        return (keys, response.Took);
    }

    // ---------------------------------------------------------------- deep paging and text side facts

    private static async Task<(double Price, int Id)> CursorAtAsync(int n)
    {
        SearchRequest r = Search(null, Sort("price"), Sort("id"));
        r.Size = n;
        r.Source = new SourceConfig(new Elastic.Clients.Elasticsearch.Core.Search.SourceFilter { Includes = Fields.FromStrings(new[] { "id", "price" }) });
        SearchResponse<Product> response = await Client.SearchAsync<Product>(r);
        Product last = response.Documents.Last();
        return (last.Price, last.Id);
    }

    /// <summary>What a plain offset does on each side, recorded once.</summary>
    private static async Task<List<string>> DeepPageProbesAsync()
    {
        var notes = new List<string>();

        SearchRequest offset = Search(null, Sort("price"), Sort("id"));
        offset.From = DeepFrom;
        SearchResponse<Product> dsl = await Client.SearchAsync<Product>(offset);
        notes.Add(dsl.IsValidResponse
            ? $"DSL from={DeepFrom}, size={Top}: answered {dsl.Hits.Count} hits"
            : $"DSL from={DeepFrom}, size={Top} refused: {Clip(dsl.ElasticsearchServerError?.Error?.RootCause?.FirstOrDefault()?.Reason ?? dsl.ElasticsearchServerError?.Error?.Reason ?? dsl.DebugInformation)}");

        string limit = $"FROM {Index} | SORT price, id | KEEP id | LIMIT {DeepFrom + Top}";
        using var response = await Client.Esql.QueryAsync(new EsqlQueryRequest { Query = limit });
        using JsonDocument doc = await JsonDocument.ParseAsync(response.Body);
        notes.Add(doc.RootElement.TryGetProperty("values", out JsonElement values)
            ? $"ES|QL has no OFFSET; `LIMIT {DeepFrom + Top}` (to drop {DeepFrom:N0} rows client-side) returned {values.GetArrayLength():N0} rows"
            : $"ES|QL `LIMIT {DeepFrom + Top}` failed: {Clip(doc.RootElement.GetRawText())}");
        return notes;
    }

    /// <summary>Total rows each side finds for "wireless" on the text field.</summary>
    private static async Task<List<string>> TextTotalsAsync()
    {
        using var response = await Client.Esql.QueryAsync(new EsqlQueryRequest
        {
            Query = $"FROM {Index} | WHERE description LIKE \"*wireless*\" | STATS n = COUNT(*)"
        });
        using JsonDocument doc = await JsonDocument.ParseAsync(response.Body);
        long like = doc.RootElement.GetProperty("values")[0][0].GetInt64();

        CountResponse count = await Client.CountAsync(new CountRequest(Index)
        {
            Query = new Dsl.Query { Match = new Dsl.MatchQuery { Field = "description", Query = "wireless" } }
        });
        return new List<string>
        {
            $"total rows: ES|QL LIKE \"*wireless*\" {like:N0}, DSL match \"wireless\" {count.Count:N0}; (a)/(b) take the first 20 by id, (c) the first 20 by score, so the pages differ even where the totals agree"
        };
    }

    // ---------------------------------------------------------------- statistics and output

    private static double Percentile(List<double> values, double p)
    {
        List<double> sorted = values.OrderBy(x => x).ToList();
        double rank = p / 100 * (sorted.Count - 1);
        int lo = (int)Math.Floor(rank), hi = (int)Math.Ceiling(rank);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }

    private static string Clip(string s) => s.Length > 200 ? s[..200] + "…" : s;

    private static string Ms(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    private static void Write(List<ScenarioResult> results, string dir, string server)
    {
        Directory.CreateDirectory(dir);
        string client = typeof(ElasticsearchClient).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "?";
        string machine = $"{RuntimeInformationText()}";

        File.WriteAllText(Path.Combine(dir, "bench.json"), JsonSerializer.Serialize(new
        {
            generated = DateTime.UtcNow,
            server,
            client,
            machine,
            documents = Docs,
            warmup = Warmup,
            measured = Measured,
            scenarios = results
        }, new JsonSerializerOptions { WriteIndented = true }));

        var md = new StringBuilder();
        md.AppendLine("# DynamicWhere.ex over LINQ to ES|QL — benchmark");
        md.AppendLine();
        md.AppendLine($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC. Elasticsearch {server}, single node in a Docker container (colima VM, " +
                      $"4 vCPU, 6 GiB; Elasticsearch heap 512 MB) on a laptop: {machine}. Elastic.Clients.Elasticsearch {client}. " +
                      $"Index `{Index}`: {Docs:N0} Product documents, one shard, no replicas, the matrix's mapping, fixed seed. " +
                      "**Only the relative numbers mean anything.**");
        md.AppendLine();
        md.AppendLine($"Method: per scenario and path, one verification run, {Warmup} warmup and {Measured} measured iterations, sequential, " +
                      "wall clock by Stopwatch around the whole client call (request, response, parsing). `took` is the server's own time, whole milliseconds " +
                      "(the provider in path (a) does not expose it). DSL requests run with `request_cache=false`.");
        md.AppendLine();
        md.AppendLine("- **(a)** the library builds the query from a request object (`Filter` or `Group`), executed by LINQ to ES|QL; " +
                      "the spike appends `Take(20)` because the library's `Page` emits `Skip`, which the provider refuses. Rows become `Product` objects.");
        md.AppendLine("- **(b)** the ES|QL text (a) renders, sent as a string through `client.Esql.QueryAsync`; only the key columns are read from the JSON.");
        md.AppendLine("- **(c)** hand-written Query DSL through `client.SearchAsync<Product>`: bool/filter with term, range, wildcard or match, sort, size 20.");
        md.AppendLine();
        md.AppendLine("| Scenario | Path | Median ms | p95 ms | Median took ms | Rows | Note |");
        md.AppendLine("|---|---|---:|---:|---:|---:|---|");
        foreach (ScenarioResult r in results)
        {
            bool first = true;
            foreach (PathResult p in r.Paths)
            {
                string note = first ? string.Join("; ", new[] { r.Verification }.Concat(r.Notes)) : "";
                md.AppendLine(p.Error is null
                    ? $"| {(first ? Cell(r.Scenario) : "")} | {Cell(p.Path)} | {Ms(p.MedianMs)} | {Ms(p.P95Ms)} | {(p.TookMedianMs is null ? "–" : Ms(p.TookMedianMs.Value))} | {p.Rows} | {Cell(note)} |"
                    : $"| {(first ? Cell(r.Scenario) : "")} | {Cell(p.Path)} | – | – | – | – | {Cell("FAILED: " + p.Error + (note.Length > 0 ? "; " + note : ""))} |");
                first = false;
            }
        }

        md.AppendLine();
        md.AppendLine("## Ratio (a) / (c) and the client-side cost of (a)");
        md.AppendLine();
        md.AppendLine($"Build = the library composes the IQueryable from the request and `ToEsqlString()` renders it, no server; " +
                      $"{BuildWarmup} warmup, {BuildIterations:N0} measured.");
        md.AppendLine();
        md.AppendLine("| Scenario | (a) median ms | (b) median ms | (c) median ms | (a)/(c) | Build mean µs | Build p95 µs |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (ScenarioResult r in results)
        {
            PathResult? a = r.Paths.FirstOrDefault(x => x.Path.StartsWith("(a)") && x.Error is null);
            PathResult? b = r.Paths.FirstOrDefault(x => x.Path.StartsWith("(b)") && x.Error is null);
            PathResult? c = r.Paths.FirstOrDefault(x => x.Path.StartsWith("(c)") && x.Error is null);
            string ratio = a is not null && c is not null && c.MedianMs > 0 ? (a.MedianMs / c.MedianMs).ToString("0.0", CultureInfo.InvariantCulture) + "×" : "–";
            md.AppendLine($"| {Cell(r.Scenario)} | {(a is null ? "–" : Ms(a.MedianMs))} | {(b is null ? "–" : Ms(b.MedianMs))} | {(c is null ? "–" : Ms(c.MedianMs))} | {ratio} | " +
                          $"{r.BuildMeanUs.ToString("0", CultureInfo.InvariantCulture)} | {r.BuildP95Us.ToString("0", CultureInfo.InvariantCulture)} |");
        }

        md.AppendLine();
        md.AppendLine("## ES|QL each scenario sent");
        md.AppendLine();
        foreach (ScenarioResult r in results)
        {
            md.AppendLine($"- {r.Scenario}: `{(r.Esql ?? "none").Replace("\n", " ")}`");
        }

        File.WriteAllText(Path.Combine(dir, "bench.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(dir, "bench.md")}");
    }

    private static string RuntimeInformationText()
    {
        string cpu = "?", memory = "?";
        try
        {
            using Process? sysctl = Process.Start(new ProcessStartInfo("sysctl", "-n machdep.cpu.brand_string hw.memsize") { RedirectStandardOutput = true });
            string[] lines = sysctl!.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            sysctl.WaitForExit();
            cpu = lines[0].Trim();
            memory = $"{long.Parse(lines[1].Trim(), CultureInfo.InvariantCulture) / (1L << 30)} GB";
        }
        catch
        {
            // not macOS: the OS line below still says what ran
        }

        return $"{cpu}, {Environment.ProcessorCount} logical CPUs, {memory} RAM, " +
               $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()}, .NET {Environment.Version}";
    }

    private static string Cell(string s) => s.Replace("\r", " ").Replace("\n", " ").Replace("|", "\\|");
}
