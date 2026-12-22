using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;

namespace DynamicWhere.Tests;

public class UtcRow
{
    public int Id { get; set; }

    public string Team { get; set; } = string.Empty;

    public DateTime At { get; set; }

    public DateTime? MaybeAt { get; set; }

    public DateTimeOffset Off { get; set; }

    public DateOnly Day { get; set; }
}

public sealed class UtcContext : DbContext
{
    public UtcContext(DbContextOptions<UtcContext> options) : base(options)
    {
    }

    public DbSet<UtcRow> Rows => Set<UtcRow>();
}

/// <summary>A PostgreSQL server as Npgsql maps it by default: every <see cref="DateTime"/> a <c>timestamptz</c>.</summary>
public sealed class UtcDateTimePostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("postgres:16-alpine").Build();

    internal static readonly UtcRow[] Seed = Enumerable.Range(1, 12).Select(i => new UtcRow
    {
        Id = i,
        Team = i % 3 == 0 ? "red" : i % 3 == 1 ? "green" : "blue",

        // Around midnight UTC on 1 and 2 September, so a day comparison in another zone would move rows.
        At = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i * 5 - 3),
        MaybeAt = i % 4 == 0 ? null : new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc).AddHours(i),
        Off = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero).AddHours(i * 5 - 3),
        Day = new DateOnly(2026, 9, 1).AddDays(i % 3)
    }).ToArray();

    public UtcContext Create(string? timezone = null) =>
        new(new DbContextOptionsBuilder<UtcContext>()
            .UseNpgsql(_server.GetConnectionString() + (timezone is null ? string.Empty : $";Timezone={timezone}"))
            .Options);

    public async Task InitializeAsync()
    {
        await _server.StartAsync();

        await using UtcContext db = Create();

        await db.Database.EnsureCreatedAsync();
        db.Rows.AddRange(Seed);
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => _server.DisposeAsync().AsTask();
}

/// <summary>
/// <see cref="DwDateOptions.UtcDateTime"/>: a deployment whose <see cref="DateTime"/> members hold UTC instants,
/// which is what Npgsql's default <c>timestamp with time zone</c> mapping requires of a compared value.
/// </summary>
/// <remarks>
/// The option is process-wide in a deployment. Each test puts it in force for its own flow with
/// <see cref="DwDates.Use"/>, so no other test in the run sees it.
/// </remarks>
public class UtcDateTimeTests : IClassFixture<UtcDateTimePostgresFixture>
{
    private readonly UtcDateTimePostgresFixture _postgres;

    public UtcDateTimeTests(UtcDateTimePostgresFixture postgres) => _postgres = postgres;

    private static DwDateOptions Utc() => new() { UtcDateTime = true };

    private static ConditionGroup Where(string field, DataType type, Operator op, params object[] values) => new()
    {
        Connector = Connector.And,
        Conditions = new() { new Condition { Sort = 1, Field = field, DataType = type, Operator = op, Values = values.ToList() } }
    };

    private static UtcContext Shape() =>
        new(new DbContextOptionsBuilder<UtcContext>().UseNpgsql("Host=localhost;Database=dw_utc_shape").Options);

    private static string Predicate(IQueryable<UtcRow> query) =>
        query.ToQueryString().Split("WHERE")[1].Replace("\r", string.Empty).Replace("\n", " ").Trim();

    // ── The option itself ──────────────────────────────────────────────────

    [Fact]
    public void It_is_off_until_declared_and_cannot_change_once_configured()
    {
        Assert.False(new DwDateOptions().UtcDateTime);
        Assert.False(DwDates.Options.UtcDateTime);

        DwDateOptions options = Utc();

        using (DwDates.Use(options))
        {
            Assert.True(DwDates.Options.UtcDateTime);
            Assert.Throws<InvalidOperationException>(() => options.UtcDateTime = false);
        }

        // Out of the scope, the process is as it was.
        Assert.False(DwDates.Options.UtcDateTime);
    }

    [Fact]
    public void It_binds_from_configuration_beside_the_formats()
    {
        IConfiguration section = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Dates:UtcDateTime"] = "true",
                ["Dates:Formats:0"] = "dd/MM/yyyy"
            })
            .Build()
            .GetSection("Dates");

        DwDateOptions options = new DwDateOptions().Bind(section);

        Assert.True(options.UtcDateTime);
        Assert.Equal(new[] { "dd/MM/yyyy" }, options.Formats);
    }

    // ── What a value is read as ────────────────────────────────────────────

    [Theory]
    [InlineData("2026-09-01", "2026-09-01T00:00:00.0000000+00:00")]
    [InlineData("2026-09-01T10:00:00", "2026-09-01T10:00:00.0000000+00:00")]
    [InlineData("2026-09-01T10:00:00Z", "2026-09-01T10:00:00.0000000+00:00")]
    [InlineData("2026-09-01T10:00:00+03:00", "2026-09-01T07:00:00.0000000+00:00")]
    [InlineData("2026-09-01 23:30-02:00", "2026-09-02T01:30:00.0000000+00:00")]
    public void A_value_for_a_DateTime_member_is_read_as_an_instant(string value, string expected)
    {
        Assert.Equal(expected, DateValue.Read(value, typeof(DateTime), "At", Utc()));
        Assert.Equal(expected, DateValue.Read(value, typeof(DateTime?), "MaybeAt", Utc()));

        // A DateTimeOffset member always read it so.
        Assert.Equal(expected, DateValue.Read(value, typeof(DateTimeOffset), "Off", new DwDateOptions()));
    }

    [Fact]
    public void Undeclared_a_DateTime_member_keeps_its_wall_clock_reading()
    {
        Assert.Equal("2026-09-01T10:00:00.0000000", DateValue.Read("2026-09-01T10:00:00", typeof(DateTime), "At", new DwDateOptions()));
        Assert.Equal("2026-09-01T00:00:00.0000000", DateValue.Read("2026-09-01", typeof(DateTime?), "MaybeAt", new DwDateOptions()));
    }

    [Fact]
    public void A_DateOnly_member_and_a_member_of_unknown_type_are_read_as_before()
    {
        Assert.Equal("2026-09-01", DateValue.Read("2026-09-01T10:00:00", typeof(DateOnly), "Day", Utc()));
        Assert.Equal(
            DateValue.Read("2026-09-01T10:00:00", null, "Alias", new DwDateOptions()),
            DateValue.Read("2026-09-01T10:00:00", null, "Alias", Utc()));
    }

    [Fact]
    public void A_declared_local_format_still_reads_and_names_a_UTC_day()
    {
        DwDateOptions options = Utc();

        options.Formats.Add("dd/MM/yyyy");

        Assert.Equal("2026-09-01T00:00:00.0000000+00:00", DateValue.Read("01/09/2026", typeof(DateTime), "At", options));
    }

    [Fact]
    public void A_local_DateTime_placed_in_Values_keeps_its_offset_for_such_a_member()
    {
        var local = new DateTime(2026, 9, 1, 15, 0, 0, DateTimeKind.Local);
        string withOffset = local.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", System.Globalization.CultureInfo.InvariantCulture);

        // Undeclared, a DateTime member holds wall-clock time and the value is written with no zone.
        Assert.Equal("2026-09-01T15:00:00", Normalizer.Normalize(new object?[] { local }, DataType.DateTime, typeof(DateTime)).Single());

        using IDisposable _ = DwDates.Use(Utc());

        // Declared, the member holds an instant: without the offset the text would be read as 15:00 UTC,
        // hours away from the moment the value holds on any host that is not at UTC.
        Assert.Equal(withOffset, Normalizer.Normalize(new object?[] { local }, DataType.DateTime, typeof(DateTime)).Single());
        Assert.Equal(withOffset, Normalizer.Normalize(new object?[] { local }, DataType.DateTime, typeof(DateTime?)).Single());

        // A day comparison still names the day the value was written for.
        Assert.Equal("2026-09-01T15:00:00", Normalizer.Normalize(new object?[] { local }, DataType.Date, typeof(DateTime)).Single());

        // And what it is read back as is the instant it holds.
        Assert.Equal(
            local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "+00:00",
            DateValue.Read(withOffset, typeof(DateTime), "At", Utc()));
    }

    // ── The SQL it builds on Npgsql ────────────────────────────────────────

    [Theory]
    [InlineData("2026-09-01", "2026-09-01T00:00:00")]
    [InlineData("2026-09-01T10:00:00", "2026-09-01T10:00:00")]
    [InlineData("2026-09-01T10:00:00Z", "2026-09-01T10:00:00")]
    [InlineData("2026-09-01T10:00:00+03:00", "2026-09-01T07:00:00")]
    public void On_Npgsql_a_DateTime_member_is_compared_with_a_UTC_value(string value, string moment)
    {
        using UtcContext db = Shape();
        using IDisposable _ = DwDates.Use(Utc());

        // Undeclared, this is the query Npgsql refuses to build: "a UTC DateTime is required".
        string sql = db.Rows.Where(Where("At", DataType.DateTime, Operator.Equal, value)).ToQueryString();

        Assert.Contains("WHERE r.\"At\" = @", sql);
        Assert.Contains($"'{moment}.0000000Z'", sql);

        string nullable = db.Rows.Where(Where("MaybeAt", DataType.DateTime, Operator.GreaterThanOrEqual, value)).ToQueryString();

        Assert.Contains("WHERE r.\"MaybeAt\" IS NOT NULL AND r.\"MaybeAt\" >= @", nullable);
        Assert.Contains($"'{moment}.0000000Z'", nullable);

        // By day, the UTC day on both sides.
        string byDay = db.Rows.Where(Where("At", DataType.Date, Operator.Equal, value)).ToQueryString();

        Assert.Contains("date_trunc('day', r.\"At\", 'UTC') = @", byDay);
        Assert.Contains($"'{moment[..10]}T00:00:00.0000000Z'", byDay);

        // The offset member's SQL is what it was, with or without the option.
        Assert.Equal(
            $"r.\"Off\" = TIMESTAMPTZ '{moment}+00:00'",
            Predicate(db.Rows.Where(Where("Off", DataType.DateTime, Operator.Equal, value))));
    }

    [Fact]
    public void Undeclared_the_predicate_is_the_one_that_always_shipped()
    {
        using UtcContext db = Shape();

        ConditionGroup Group() => Where("At", DataType.DateTime, Operator.Equal, "2026-09-01T10:00:00");

        // With nothing declared Npgsql is handed a DateTime of no kind, as every release before this one did.
        string before = Assert.Throws<ArgumentException>(() => db.Rows.Where(Group()).ToQueryString()).Message;

        Assert.Contains("Unspecified", before);

        using (DwDates.Use(Utc()))
        {
            Assert.Contains("'2026-09-01T10:00:00.0000000Z'", db.Rows.Where(Group()).ToQueryString());
        }

        // And the scope left nothing behind.
        Assert.Equal(before, Assert.Throws<ArgumentException>(() => db.Rows.Where(Group()).ToQueryString()).Message);

        using var connection = new SqliteConnection("DataSource=:memory:");
        using var sqlite = new UtcContext(new DbContextOptionsBuilder<UtcContext>().UseSqlite(connection).Options);

        Assert.Contains("'2026-09-01 10:00:00'", sqlite.Rows.Where(Group()).ToQueryString());
    }

    // ── In memory ──────────────────────────────────────────────────────────

    [Fact]
    public void In_memory_the_rows_are_the_ones_at_that_instant()
    {
        IQueryable<UtcRow> rows = UtcDateTimePostgresFixture.Seed.AsQueryable();
        DateTime moment = UtcDateTimePostgresFixture.Seed[4].At;

        using IDisposable _ = DwDates.Use(Utc());

        Assert.Equal(
            rows.Where(r => r.At >= moment).Select(r => r.Id),
            rows.Where(Where("At", DataType.DateTime, Operator.GreaterThanOrEqual, moment.ToString("yyyy-MM-ddTHH:mm:ssZ"))).Select(r => r.Id));

        // Written in another zone, it is the same instant.
        Assert.Equal(
            rows.Where(r => r.At == moment).Select(r => r.Id),
            rows.Where(Where("At", DataType.DateTime, Operator.Equal, new DateTimeOffset(moment).ToOffset(TimeSpan.FromHours(3)).ToString("yyyy-MM-ddTHH:mm:sszzz"))).Select(r => r.Id));
    }

    // ── On a real PostgreSQL, with Npgsql's default mapping ────────────────

    [Fact]
    public async Task On_PostgreSQL_undeclared_a_DateTime_member_cannot_be_compared_and_declared_it_can()
    {
        await using UtcContext db = _postgres.Create();

        // What the option is for: the provider takes only a UTC value for a timestamp with time zone.
        Exception refused = await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Rows.Where(Where("At", DataType.Date, Operator.Equal, "2026-09-01")).ToListAsync());

        // The provider's own refusal of the value's kind, not a connection that failed.
        Assert.Contains("Unspecified", refused.ToString());

        using IDisposable _ = DwDates.Use(Utc());

        Assert.NotEmpty(await db.Rows.Where(Where("At", DataType.Date, Operator.Equal, "2026-09-01")).ToListAsync());
    }

    [Fact]
    public async Task On_PostgreSQL_every_comparison_finds_the_rows_LINQ_finds()
    {
        await using UtcContext db = _postgres.Create();
        using IDisposable _ = DwDates.Use(Utc());

        DateTime low = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        DateTime high = new(2026, 9, 2, 12, 0, 0, DateTimeKind.Utc);
        const string Low = "2026-09-01T12:00:00Z";
        const string High = "2026-09-02T12:00:00Z";

        async Task Same(IQueryable<UtcRow> expected, ConditionGroup group, string what)
        {
            List<int> want = await expected.Select(r => r.Id).OrderBy(id => id).ToListAsync();
            List<int> got = await db.Rows.Where(group).Select(r => r.Id).OrderBy(id => id).ToListAsync();

            Assert.True(want.SequenceEqual(got), $"{what}: expected [{string.Join(",", want)}], got [{string.Join(",", got)}]");
            Assert.True(want.Count > 0 || what.Contains("none"), $"{what}: the baseline is empty, so it proves nothing");
        }

        await Same(db.Rows.Where(r => r.At == UtcDateTimePostgresFixture.Seed[2].At), Where("At", DataType.DateTime, Operator.Equal, "2026-09-01T12:00:00Z"), "Equal");
        await Same(db.Rows.Where(r => r.At != low), Where("At", DataType.DateTime, Operator.NotEqual, Low), "NotEqual");
        await Same(db.Rows.Where(r => r.At > low), Where("At", DataType.DateTime, Operator.GreaterThan, Low), "GreaterThan");
        await Same(db.Rows.Where(r => r.At <= low), Where("At", DataType.DateTime, Operator.LessThanOrEqual, Low), "LessThanOrEqual");
        await Same(db.Rows.Where(r => r.At >= low && r.At <= high), Where("At", DataType.DateTime, Operator.Between, Low, High), "Between");
        await Same(db.Rows.Where(r => r.At < low || r.At > high), Where("At", DataType.DateTime, Operator.NotBetween, Low, High), "NotBetween");

        // The same instant written three hours east.
        await Same(db.Rows.Where(r => r.At > low), Where("At", DataType.DateTime, Operator.GreaterThan, "2026-09-01T15:00:00+03:00"), "GreaterThan, by offset");

        // A nullable member: never its NULL rows.
        await Same(db.Rows.Where(r => r.MaybeAt != null && r.MaybeAt > low), Where("MaybeAt", DataType.DateTime, Operator.GreaterThan, Low), "nullable GreaterThan");
        await Same(db.Rows.Where(r => r.MaybeAt == null), Where("MaybeAt", DataType.DateTime, Operator.IsNull), "nullable IsNull");

        // By day: the UTC day, whatever the session's time zone would make of it.
        DateTime day = new(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime next = day.AddDays(1);

        await Same(db.Rows.Where(r => r.At >= day && r.At < next), Where("At", DataType.Date, Operator.Equal, "2026-09-01"), "Date Equal");
        await Same(db.Rows.Where(r => r.At >= next), Where("At", DataType.Date, Operator.GreaterThan, "2026-09-01"), "Date GreaterThan");
        await Same(db.Rows.Where(r => r.MaybeAt != null && r.MaybeAt >= day && r.MaybeAt < next), Where("MaybeAt", DataType.Date, Operator.Equal, "2026-09-01"), "nullable Date Equal");

        // A C# value in Values: one of Kind Utc, and one of Kind Local holding the same instant.
        await Same(db.Rows.Where(r => r.At > low), Where("At", DataType.DateTime, Operator.GreaterThan, low), "a UTC DateTime value");
        await Same(db.Rows.Where(r => r.At > low), Where("At", DataType.DateTime, Operator.GreaterThan, low.ToLocalTime()), "a local DateTime value");

        // The members the option does not touch.
        await Same(db.Rows.Where(r => r.Off > new DateTimeOffset(low)), Where("Off", DataType.DateTime, Operator.GreaterThan, Low), "DateTimeOffset");
        await Same(db.Rows.Where(r => r.Day == new DateOnly(2026, 9, 2)), Where("Day", DataType.Date, Operator.Equal, "2026-09-02"), "DateOnly");
    }

    [Theory]
    [InlineData("Asia/Tokyo")]
    [InlineData("America/Los_Angeles")]
    public async Task On_PostgreSQL_the_day_compared_is_the_UTC_day_whatever_zone_the_session_is_in(string timezone)
    {
        await using UtcContext db = _postgres.Create(timezone);
        using IDisposable _ = DwDates.Use(Utc());

        Assert.Equal(timezone, await db.Database.SqlQueryRaw<string>("SELECT current_setting('TimeZone') AS \"Value\"").SingleAsync());

        DateTime day = new(2026, 9, 2, 0, 0, 0, DateTimeKind.Utc);
        DateTime next = day.AddDays(1);

        List<int> expected = UtcDateTimePostgresFixture.Seed.Where(r => r.At >= day && r.At < next).Select(r => r.Id).ToList();

        Assert.NotEmpty(expected);
        Assert.Equal(expected, await db.Rows.Where(Where("At", DataType.Date, Operator.Equal, "2026-09-02")).OrderBy(r => r.Id).Select(r => r.Id).ToListAsync());
        Assert.Equal(
            UtcDateTimePostgresFixture.Seed.Where(r => r.At < day || r.At >= next).Select(r => r.Id),
            await db.Rows.Where(Where("At", DataType.Date, Operator.NotBetween, "2026-09-02", "2026-09-02")).OrderBy(r => r.Id).Select(r => r.Id).ToListAsync());
        Assert.Equal(
            UtcDateTimePostgresFixture.Seed.Where(r => r.At > day.AddHours(12)).Select(r => r.Id),
            await db.Rows.Where(Where("At", DataType.DateTime, Operator.GreaterThan, "2026-09-02T12:00:00Z")).OrderBy(r => r.Id).Select(r => r.Id).ToListAsync());
    }

    [Fact]
    public async Task On_PostgreSQL_segment_sets_and_a_having_by_day_run_over_such_a_member()
    {
        await using UtcContext db = _postgres.Create();
        using IDisposable _ = DwDates.Use(Utc());

        DateTime early = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        DateTime late = new(2026, 9, 2, 12, 0, 0, DateTimeKind.Utc);

        var union = await db.Rows.ToListAsync(new Segment
        {
            ConditionSets = new()
            {
                new ConditionSet { Sort = 1, ConditionGroup = Where("At", DataType.DateTime, Operator.LessThan, "2026-09-01T12:00:00Z") },
                new ConditionSet { Sort = 2, Intersection = Intersection.Union, ConditionGroup = Where("At", DataType.DateTime, Operator.GreaterThan, "2026-09-02T12:00:00Z") }
            },
            Orders = new() { new OrderBy { Sort = 1, Field = "Id" } }
        });

        Assert.Equal(
            UtcDateTimePostgresFixture.Seed.Where(r => r.At < early || r.At > late).Select(r => r.Id),
            union.Data.Select(r => r.Id));

        var summary = await db.Rows.ToListAsync(new Summary
        {
            GroupBy = new GroupBy
            {
                Fields = new() { "Team" },
                AggregateBy = new() { new AggregateBy { Field = "At", Alias = "First", Aggregator = Aggregator.Minimum } }
            },
            Having = Where("First", DataType.Date, Operator.Equal, "2026-09-01")
        });

        int teams = UtcDateTimePostgresFixture.Seed.GroupBy(r => r.Team).Count(g => g.Min(r => r.At).Date == new DateTime(2026, 9, 1));

        Assert.True(teams > 0);
        Assert.Equal(teams, summary.TotalCount);
    }

    [Fact]
    public async Task On_PostgreSQL_a_filter_and_a_having_over_such_a_member_run()
    {
        await using UtcContext db = _postgres.Create();
        using IDisposable _ = DwDates.Use(Utc());

        DateTime low = new(2026, 9, 2, 0, 0, 0, DateTimeKind.Utc);

        var page = await db.Rows.ToListAsync(new Filter
        {
            ConditionGroup = Where("At", DataType.DateTime, Operator.GreaterThanOrEqual, "2026-09-02T00:00:00Z"),
            Orders = new() { new OrderBy { Sort = 1, Field = "At", Direction = Direction.Descending } },
            Page = new PageBy { PageNumber = 1, PageSize = 3 }
        });

        List<int> expected = await db.Rows.Where(r => r.At >= low).OrderByDescending(r => r.At).Select(r => r.Id).ToListAsync();

        Assert.Equal(expected.Count, page.TotalCount);
        Assert.Equal(expected.Take(3), page.Data.Select(r => r.Id));

        var summary = await db.Rows.ToListAsync(new Summary
        {
            GroupBy = new GroupBy
            {
                Fields = new() { "Team" },
                AggregateBy = new() { new AggregateBy { Field = "At", Alias = "Last", Aggregator = Aggregator.Maximum } }
            },
            Having = Where("Last", DataType.DateTime, Operator.GreaterThan, "2026-09-03T04:00:00Z")
        });

        DateTime bar = new(2026, 9, 3, 4, 0, 0, DateTimeKind.Utc);
        int teams = (await db.Rows.GroupBy(r => r.Team).Select(g => g.Max(r => r.At)).ToListAsync()).Count(last => last > bar);

        Assert.True(teams > 0 && teams < 3, "the bar should keep some teams and drop others");
        Assert.Equal(teams, summary.TotalCount);
    }
}
