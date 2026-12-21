using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Elastic.Esql.Extensions;

namespace ElasticSpike;

/// <summary>
/// One request. <see cref="Compose"/> builds the composable form, which TRANSLATE renders and, when there
/// is no <see cref="Terminal"/>, EXECUTE enumerates. <see cref="Terminal"/> runs a terminal method end to end.
/// <see cref="Oracle"/> overrides what runs on Sqlite, so a workaround is checked against the library's
/// own answer rather than against itself.
/// </summary>
public sealed record Case(
    string Name,
    string Area,
    bool Ordered,
    Func<ISource, IQueryable>? Compose,
    Func<ISource, Task<object?>>? Terminal = null,
    Func<ISource, Task<object?>>? Oracle = null,
    Func<ElasticSource, Task<string>>? Info = null)
{
    public bool Workaround => Name.EndsWith("[workaround]", StringComparison.Ordinal);

    /// <summary>Shown for what it reveals, never counted in an area or the overall line.</summary>
    public bool Informational => Area == Cases.FullText;
}

public enum Outcome { Pass, Fail, NotApplicable, Skipped }

public sealed class StageResult
{
    public Outcome Outcome { get; set; }
    public string? Detail { get; set; }
    public string? ErrorType { get; set; }
    public string? At { get; set; }
}

public sealed class CaseResult
{
    public string Name { get; set; } = "";
    public string Area { get; set; } = "";
    public bool Workaround { get; set; }
    public bool Informational { get; set; }
    public StageResult Translate { get; set; } = new();
    public StageResult Execute { get; set; } = new();
    public StageResult Match { get; set; } = new();
    public string? Esql { get; set; }
    public string? Note { get; set; }
    public string? Cause { get; set; }
}

public static class Runner
{
    private static readonly TimeSpan StageTimeout = TimeSpan.FromSeconds(60);

    public static async Task<List<CaseResult>> RunAsync(IReadOnlyList<Case> cases, ISource elastic, ISource oracle, bool elasticUp)
    {
        var results = new List<CaseResult>();
        foreach (Case c in cases)
        {
            CaseResult r = await RunOneAsync(c, elastic, oracle, elasticUp);
            results.Add(r);
            Console.WriteLine($"  {Mark(r.Translate)} {Mark(r.Execute)} {Mark(r.Match)}  {c.Name}");
        }

        return results;
    }

    private static string Mark(StageResult s) => s.Outcome switch
    {
        Outcome.Pass => "ok ",
        Outcome.Fail => "XX ",
        Outcome.NotApplicable => "-- ",
        _ => ".. "
    };

    private static async Task<CaseResult> RunOneAsync(Case c, ISource elastic, ISource oracle, bool elasticUp)
    {
        var r = new CaseResult { Name = c.Name, Area = c.Area, Workaround = c.Workaround, Informational = c.Informational };

        // TRANSLATE: render the composable form without a server.
        if (c.Compose is null)
        {
            r.Translate = new StageResult { Outcome = Outcome.NotApplicable, Detail = "terminal only: no composable form" };
        }
        else
        {
            try
            {
                IQueryable q = c.Compose(elastic);
                r.Esql = await WithTimeout(() => Task.FromResult(ToEsql(q)));
                r.Translate = new StageResult { Outcome = Outcome.Pass };
            }
            catch (Exception ex)
            {
                r.Translate = Failed(ex);
            }
        }

        // EXECUTE: the server answers.
        object? actual = null;
        if (!elasticUp)
        {
            r.Execute = new StageResult { Outcome = Outcome.Skipped, Detail = "Elastic not reachable" };
            r.Match = new StageResult { Outcome = Outcome.Skipped, Detail = "Elastic not reachable" };
            r.Cause = CauseOf(r);
            return r;
        }

        try
        {
            actual = await WithTimeout(() => Run(c.Terminal, c.Compose, elastic));
            r.Execute = new StageResult { Outcome = Outcome.Pass };
        }
        catch (Exception ex)
        {
            r.Execute = Failed(ex);
        }

        // MATCH: same rows as EF Core on Sqlite.
        if (r.Execute.Outcome != Outcome.Pass)
        {
            r.Match = new StageResult { Outcome = Outcome.Skipped, Detail = "not executed" };

            // A request the library refuses on EF Core as well is no gap of the provider: say so.
            try
            {
                await WithTimeout(() => Run(c.Oracle ?? c.Terminal, c.Compose, oracle));
            }
            catch (Exception ex)
            {
                r.Note = "fails on EF Core Sqlite too: " + Message(ex);
            }
        }
        else
        {
            object? expected;
            try
            {
                expected = await WithTimeout(() => Run(c.Oracle ?? c.Terminal, c.Compose, oracle));
            }
            catch (Exception ex)
            {
                r.Match = new StageResult { Outcome = Outcome.Fail, ErrorType = "OracleError", Detail = "oracle failed: " + Message(ex) };
                r.Cause = CauseOf(r);
                return r;
            }

            Shape a = Normalize(actual), e = Normalize(expected);
            string? diff = Compare(a, e, c.Ordered);
            r.Match = diff is null
                ? new StageResult { Outcome = Outcome.Pass, Detail = $"{e.Rows.Count} rows{(e.Header is null ? "" : ", " + e.Header)}" }
                : new StageResult { Outcome = Outcome.Fail, ErrorType = "Mismatch", Detail = diff };
        }

        // An informational case also says what the native query answers on the same field.
        if (c.Info is not null && elastic is ElasticSource es)
        {
            try
            {
                r.Note = await WithTimeout(() => c.Info(es));
            }
            catch (Exception ex)
            {
                r.Note = "info failed: " + Message(ex);
            }
        }

        r.Cause = CauseOf(r);
        return r;
    }

    /// <summary>Cases counted in the areas and the overall line: no workaround, nothing informational.</summary>
    public static List<CaseResult> Counted(IEnumerable<CaseResult> results) => results.Where(x => !x.Workaround && !x.Informational).ToList();

    private static async Task<object?> Run(Func<ISource, Task<object?>>? terminal, Func<ISource, IQueryable>? compose, ISource source)
    {
        if (terminal is not null)
        {
            return await terminal(source);
        }

        IQueryable q = compose!(source);
        var rows = new List<object?>();
        foreach (object? row in q)
        {
            rows.Add(row);
        }

        return rows;
    }

    private static async Task<T> WithTimeout<T>(Func<Task<T>> work)
    {
        Task<T> task = Task.Run(work);
        if (await Task.WhenAny(task, Task.Delay(StageTimeout)) != task)
        {
            throw new TimeoutException($"stage exceeded {StageTimeout.TotalSeconds}s");
        }

        return await task;
    }

    public static string ToEsql(IQueryable q)
    {
        MethodInfo m = typeof(EsqlQueryableExtensions).GetMethods()
            .Single(x => x.Name == "ToEsqlString" && x.IsGenericMethodDefinition)
            .MakeGenericMethod(q.ElementType);
        try
        {
            return (string)m.Invoke(null, new object[] { q, true })!;
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            throw tie.InnerException;
        }
    }

    private static Exception Root(Exception ex)
    {
        while ((ex is TargetInvocationException || ex is AggregateException) && ex.InnerException is not null)
        {
            ex = ex.InnerException;
        }

        return ex;
    }

    private static string Message(Exception ex)
    {
        ex = Root(ex);
        string msg = ex.Message;
        if (ex.InnerException is not null && ex.InnerException.Message != msg)
        {
            msg += " -> " + Root(ex.InnerException).Message;
        }

        return $"{ex.GetType().Name}: {msg}";
    }

    private static StageResult Failed(Exception ex) => new()
    {
        Outcome = Outcome.Fail,
        ErrorType = Root(ex).GetType().Name,
        Detail = Message(ex),
        At = Frames(Root(ex))
    };

    /// <summary>The first frames in the library or the provider, which say who threw.</summary>
    private static string? Frames(Exception ex) =>
        ex.StackTrace is null ? null : string.Join(" < ", ex.StackTrace.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Contains("DynamicWhere.ex") || l.Contains("Elastic.Esql") || l.Contains("Elastic.Clients") || l.Contains("System.Linq.Dynamic"))
            .Select(l => Regex.Replace(l, @"^at | in /.*$", ""))
            .Take(3));

    // ---------------------------------------------------------------- failure causes

    /// <summary>The first failing stage's error, reduced to a cause shared by every case it blocks.</summary>
    private static string? CauseOf(CaseResult r)
    {
        StageResult? s = r.Translate.Outcome == Outcome.Fail ? r.Translate
            : r.Execute.Outcome == Outcome.Fail ? r.Execute
            : r.Match.Outcome == Outcome.Fail ? r.Match
            : null;
        if (s is null)
        {
            return null;
        }

        string stage = s == r.Translate ? "translate" : s == r.Execute ? "execute" : "match";
        string d = s.Detail ?? "";

        if (r.Note?.StartsWith("fails on EF Core", StringComparison.Ordinal) == true)
        {
            stage = "library, not Elastic (fails on EF Core too)";
        }

        // Rules read the case name, the stage's error and the ES|QL, so a silent wrong answer can be named too.
        string probe = $"{r.Name} :: {stage} :: {d} :: {r.Esql}";
        foreach ((string pattern, string cause) in Classifier.Rules)
        {
            if (Regex.IsMatch(probe, pattern, RegexOptions.IgnoreCase))
            {
                return $"{stage}: {cause}";
            }
        }

        // Fallback: the message with the specifics taken out.
        string generic = Regex.Replace(d, "\"[^\"]*\"|'[^']*'|\\[[^\\]]*\\]|\\d+", "_");
        return $"{stage}: {(generic.Length > 140 ? generic[..140] + "…" : generic)}";
    }

    // ---------------------------------------------------------------- normalization

    private sealed record Shape(string? Header, List<string> Rows);

    private static Shape Normalize(object? result)
    {
        if (result is null)
        {
            return new Shape("null", new());
        }

        Type t = result.GetType();
        string? header = null;
        object? data = result;

        // FilterResult<T>, SegmentResult<T>, SummaryResult: compare the paging numbers and the rows.
        PropertyInfo? total = t.GetProperty("TotalCount");
        PropertyInfo? dataProp = t.GetProperty("Data");
        if (total is not null && dataProp is not null)
        {
            header = $"total={total.GetValue(result)} pages={t.GetProperty("PageCount")?.GetValue(result)}";
            data = dataProp.GetValue(result);
        }

        var rows = new List<string>();
        if (data is IEnumerable e and not string)
        {
            foreach (object? row in e)
            {
                rows.Add(Row(row));
            }
        }
        else
        {
            rows.Add(Value(data));
        }

        return new Shape(header, rows);
    }

    private static string Row(object? row)
    {
        if (row is null)
        {
            return "null";
        }

        if (row is IDictionary<string, object?> dict)
        {
            return string.Join("|", dict.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={Value(kv.Value)}"));
        }

        Type t = row.GetType();
        if (t.IsPrimitive || row is string || row is decimal || row is DateTime || t.IsEnum)
        {
            return Value(row);
        }

        return string.Join("|", t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => $"{p.Name}={Value(SafeGet(p, row))}"));
    }

    private static object? SafeGet(PropertyInfo p, object o)
    {
        try
        {
            return p.GetValue(o);
        }
        catch (Exception ex)
        {
            return "<" + Root(ex).GetType().Name + ">";
        }
    }

    private static string Value(object? v) => v switch
    {
        null => "null",
        double d => Math.Round(d, 2).ToString("0.##", CultureInfo.InvariantCulture),
        float f => Math.Round(f, 2).ToString("0.##", CultureInfo.InvariantCulture),
        decimal m => Math.Round(m, 2).ToString("0.##", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? ""
    };

    private static string? Compare(Shape actual, Shape expected, bool ordered)
    {
        if (actual.Header != expected.Header)
        {
            return $"paging differs: elastic {actual.Header}, sqlite {expected.Header}";
        }

        if (actual.Rows.Count != expected.Rows.Count)
        {
            return $"row count differs: elastic {actual.Rows.Count}, sqlite {expected.Rows.Count}";
        }

        List<string> a = actual.Rows, e = expected.Rows;
        if (!ordered)
        {
            a = a.OrderBy(x => x, StringComparer.Ordinal).ToList();
            e = e.OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != e[i])
            {
                return $"{(ordered ? "row " + i : "rows")} differ: elastic [{Clip(a[i])}] vs sqlite [{Clip(e[i])}]";
            }
        }

        return null;
    }

    private static string Clip(string s) => s.Length > 160 ? s[..160] + "…" : s;

    // ---------------------------------------------------------------- output

    public static void Write(List<CaseResult> results, string dir, string header)
    {
        Directory.CreateDirectory(dir);

        File.WriteAllText(Path.Combine(dir, "matrix.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        }));

        var md = new StringBuilder();
        md.AppendLine("# DynamicWhere.ex over LINQ to ES|QL — coverage matrix");
        md.AppendLine();
        md.AppendLine(header);
        md.AppendLine();
        md.AppendLine("Stages: **translate** = `ToEsqlString` renders the composable form; **execute** = Elasticsearch answers; " +
                      "**match** = rows equal EF Core on Sqlite for the same request (count, order when ordered, every column). " +
                      "`ok` pass, `FAIL` fail, `n/a` no composable form, `skip` an earlier stage failed.");
        md.AppendLine();

        md.AppendLine("## Summary");
        md.AppendLine();
        md.AppendLine("Workaround cases are counted only under *Workarounds*, and *FullText* cases are informational: neither is counted in an area or the overall line.");
        md.AppendLine();
        md.AppendLine("| Area | Cases | Translate | Execute | Match | Fail on EF Core too |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|");

        List<CaseResult> plain = Counted(results);
        foreach (var g in plain.GroupBy(x => x.Area))
        {
            md.AppendLine(SummaryRow(g.Key, g.ToList()));
        }

        md.AppendLine(SummaryRow("**Overall**", plain));
        List<CaseResult> work = results.Where(x => x.Workaround).ToList();
        if (work.Count > 0)
        {
            md.AppendLine(SummaryRow("Workarounds", work));
        }

        List<CaseResult> info = results.Where(x => x.Informational).ToList();
        if (info.Count > 0)
        {
            md.AppendLine(SummaryRow("FullText (informational)", info));
        }

        md.AppendLine();
        md.AppendLine("Translate counts only cases that have a composable form; execute and match count every case. " +
                      "*Fail on EF Core too* counts cases the library refuses on Sqlite as well: no gap of Elastic, but still counted as failures above.");
        md.AppendLine();

        md.AppendLine("## Failure causes, by cases blocked");
        md.AppendLine();
        md.AppendLine("The first failing stage of each case (workarounds and informational cases excluded).");
        md.AppendLine();
        md.AppendLine("| Cases | Cause | Examples |");
        md.AppendLine("|---:|---|---|");
        foreach (var g in plain.Where(x => x.Cause is not null).GroupBy(x => x.Cause!).OrderByDescending(g => g.Count()).ThenBy(g => g.Key))
        {
            md.AppendLine($"| {g.Count()} | {Cell(g.Key, 200)} | {Cell(string.Join(", ", g.Take(3).Select(x => x.Name)), 200)} |");
        }

        md.AppendLine();
        md.AppendLine("## Cases");
        md.AppendLine();
        md.AppendLine("| Case | Area | Translate | Execute | Match | ES\\|QL or error | Note |");
        md.AppendLine("|---|---|---|---|---|---|---|");
        foreach (CaseResult r in results)
        {
            string shown = r.Translate.Outcome == Outcome.Pass
                ? "`" + Cell(r.Esql ?? "", 400).Replace("`", "'") + "`"
                : Cell(r.Translate.Detail ?? "", 300);
            string note = r.Execute.Outcome == Outcome.Fail ? r.Execute.Detail ?? ""
                : r.Match.Detail ?? "";
            if (r.Note is not null)
            {
                note = r.Note + " ⏎ " + note;
            }
            md.AppendLine($"| {Cell(r.Name, 120)} | {r.Area} | {Short(r.Translate)} | {Short(r.Execute)} | {Short(r.Match)} | {shown} | {Cell(note, 220)} |");
        }

        File.WriteAllText(Path.Combine(dir, "matrix.md"), md.ToString());
    }

    private static string SummaryRow(string area, List<CaseResult> rs)
    {
        int translatable = rs.Count(x => x.Translate.Outcome != Outcome.NotApplicable);
        int t = rs.Count(x => x.Translate.Outcome == Outcome.Pass);
        int e = rs.Count(x => x.Execute.Outcome == Outcome.Pass);
        int m = rs.Count(x => x.Match.Outcome == Outcome.Pass);
        int library = rs.Count(x => x.Note?.StartsWith("fails on EF Core", StringComparison.Ordinal) == true);
        return $"| {area} | {rs.Count} | {Pct(t, translatable)} | {Pct(e, rs.Count)} | {Pct(m, rs.Count)} | {library} |";
    }

    public static string Pct(int n, int of) => of == 0 ? "–" : $"{n}/{of} ({100.0 * n / of:0}%)";

    private static string Short(StageResult s) => s.Outcome switch
    {
        Outcome.Pass => "ok",
        Outcome.Fail => "FAIL",
        Outcome.NotApplicable => "n/a",
        _ => "skip"
    };

    private static string Cell(string s, int max)
    {
        s = s.Replace("\r", " ").Replace("\n", " ⏎ ").Replace("|", "\\|");
        return s.Length > max ? s[..max] + "…" : s;
    }
}
