using System.Reflection;
using ElasticSpike;

// Dates: the library reads a value with no zone as UTC, and the seed is UTC. Run the process in UTC
// so local-time conversions cannot make the oracle and Elastic disagree for reasons of their own.
Environment.SetEnvironmentVariable("TZ", "UTC");
TimeZoneInfo.ClearCachedData();

string root = FindSpikeFolder();
string resultsDir = Path.Combine(root, "results");

// `-- bench`: the timing run against its own larger index; the matrix run is untouched.
if (args.Length > 0 && args[0] == "bench")
{
    await Bench.RunAsync(resultsDir);
    return;
}

Console.WriteLine($"Local time zone: {TimeZoneInfo.Local.Id}");
SeedData seed = Seeder.Build();

using var sqlite = new SqliteSource();
sqlite.Load(seed);
Console.WriteLine($"Sqlite seeded: {Seeder.RowsPerType} rows x 4 types");

var elastic = new ElasticSource();
bool up = await ElasticSource.WaitHealthyAsync(TimeSpan.FromSeconds(90));
string serverVersion = "not reachable";
if (up)
{
    serverVersion = await ElasticSource.VersionAsync();
    await ElasticSource.LoadAsync(seed);
    Console.WriteLine($"Elastic {serverVersion} seeded and refreshed");
}
else
{
    Console.WriteLine("Elastic not reachable: only TRANSLATE runs.");
}

List<Case> cases = Cases.Build(seed);
Console.WriteLine($"Running {cases.Count} cases (translate execute match):");
List<CaseResult> results = await Runner.RunAsync(cases, elastic, sqlite, up);

string clientVersion = typeof(Elastic.Clients.Elasticsearch.ElasticsearchClient).Assembly
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
string esqlVersion = typeof(Elastic.Esql.Extensions.EsqlQueryableExtensions).Assembly
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
string dwVersion = typeof(DynamicWhere.ex.Source.Extension).Assembly.GetName().Version?.ToString() ?? "?";

string header =
    $"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC. Elasticsearch server {serverVersion}; " +
    $"Elastic.Clients.Elasticsearch {clientVersion.Split('+')[0]}; Elastic.Esql {esqlVersion.Split('+')[0]}; " +
    $"DynamicWhere.ex {dwVersion} (unchanged, project reference); oracle EF Core Sqlite in memory. " +
    $"{Seeder.RowsPerType} rows per type, fixed seed.";

Runner.Write(results, resultsDir, header);

List<CaseResult> plain = Runner.Counted(results);
Console.WriteLine();
Console.WriteLine($"Overall (no workarounds): translate {Runner.Pct(plain.Count(r => r.Translate.Outcome == Outcome.Pass), plain.Count(r => r.Translate.Outcome != Outcome.NotApplicable))}, " +
                  $"execute {Runner.Pct(plain.Count(r => r.Execute.Outcome == Outcome.Pass), plain.Count)}, " +
                  $"match {Runner.Pct(plain.Count(r => r.Match.Outcome == Outcome.Pass), plain.Count)}");
Console.WriteLine($"Wrote {Path.Combine(resultsDir, "matrix.md")}");

static string FindSpikeFolder()
{
    // Run from anywhere: walk up from the binary to the folder holding the project file.
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ElasticSpike.csproj")))
    {
        dir = dir.Parent;
    }

    return dir?.FullName ?? Directory.GetCurrentDirectory();
}
