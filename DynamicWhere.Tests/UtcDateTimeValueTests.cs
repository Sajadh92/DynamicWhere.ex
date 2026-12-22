using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.Tests;

public class UtcValueRow
{
    public int Id { get; set; }

    public DateTime At { get; set; }

    public DateTime? MaybeAt { get; set; }
}

public sealed class UtcValueContext : DbContext
{
    public UtcValueContext(DbContextOptions<UtcValueContext> options) : base(options)
    {
    }

    public DbSet<UtcValueRow> Rows => Set<UtcValueRow>();
}

/// <summary>
/// <see cref="DwDateOptions.UtcDateTime"/> where no PostgreSQL is needed: what a value is read as, what the
/// expression parser makes of the literal, and what a provider with no time zones answers. Runs on the
/// EF Core floor as well, where the container-backed suite does not.
/// </summary>
public class UtcDateTimeValueTests
{
    private static DwDateOptions Utc() => new() { UtcDateTime = true };

    private static readonly UtcValueRow[] Seed = Enumerable.Range(1, 10).Select(i => new UtcValueRow
    {
        Id = i,
        At = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i * 5 - 3),
        MaybeAt = i % 3 == 0 ? null : new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc).AddHours(i)
    }).ToArray();

    private static ConditionGroup Where(string field, DataType type, Operator op, params object[] values) => new()
    {
        Connector = Connector.And,
        Conditions = new() { new Condition { Sort = 1, Field = field, DataType = type, Operator = op, Values = values.ToList() } }
    };

    [Fact]
    public void The_literal_parses_and_compares_the_instant_in_memory()
    {
        IQueryable<UtcValueRow> rows = Seed.AsQueryable();
        DateTime low = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        DateTime high = new(2026, 9, 2, 12, 0, 0, DateTimeKind.Utc);
        DateTime day = new(2026, 9, 2, 0, 0, 0, DateTimeKind.Utc);

        using IDisposable _ = DwDates.Use(Utc());

        void Same(IEnumerable<UtcValueRow> expected, ConditionGroup group, string what)
        {
            int[] want = expected.Select(r => r.Id).ToArray();

            Assert.True(want.Length > 0, $"{what}: an empty baseline proves nothing");
            Assert.Equal(want, rows.Where(group).Select(r => r.Id).ToArray());
        }

        Same(Seed.Where(r => r.At > low), Where("At", DataType.DateTime, Operator.GreaterThan, "2026-09-01T12:00:00Z"), "GreaterThan");
        Same(Seed.Where(r => r.At > low), Where("At", DataType.DateTime, Operator.GreaterThan, "2026-09-01T15:00:00+03:00"), "by offset");
        Same(Seed.Where(r => r.At >= low && r.At <= high), Where("At", DataType.DateTime, Operator.Between, "2026-09-01T12:00:00Z", "2026-09-02T12:00:00Z"), "Between");
        Same(Seed.Where(r => r.At < low || r.At > high), Where("At", DataType.DateTime, Operator.NotBetween, "2026-09-01T12:00:00Z", "2026-09-02T12:00:00Z"), "NotBetween");
        Same(Seed.Where(r => r.MaybeAt != null && r.MaybeAt != low.AddHours(1)), Where("MaybeAt", DataType.DateTime, Operator.NotEqual, "2026-09-01T13:00:00Z"), "nullable NotEqual");
        Same(Seed.Where(r => r.MaybeAt != null), Where("MaybeAt", DataType.DateTime, Operator.IsNotNull), "IsNotNull");

        // By day: the UTC day of the member against the UTC day of the value.
        Same(Seed.Where(r => r.At.Date == day), Where("At", DataType.Date, Operator.Equal, "2026-09-02"), "Date Equal");
        Same(Seed.Where(r => r.At.Date != day), Where("At", DataType.Date, Operator.NotEqual, "2026-09-02"), "Date NotEqual");
        Same(Seed.Where(r => r.At.Date < day), Where("At", DataType.Date, Operator.LessThan, "2026-09-02"), "Date LessThan");
        Same(Seed.Where(r => r.At.Date >= day && r.At.Date <= day.AddDays(1)), Where("At", DataType.Date, Operator.Between, "2026-09-02", "2026-09-03"), "Date Between");
        Same(Seed.Where(r => r.At.Date < day || r.At.Date > day), Where("At", DataType.Date, Operator.NotBetween, "2026-09-02", "2026-09-02"), "Date NotBetween");

        // 23:30 at two hours behind is already the next day in UTC, and 01:00 at three hours ahead is still the day before.
        Same(Seed.Where(r => r.At.Date == day), Where("At", DataType.Date, Operator.Equal, "2026-09-01T23:30:00-02:00"), "Date, value behind UTC");
        Same(Seed.Where(r => r.At.Date == day), Where("At", DataType.Date, Operator.Equal, "2026-09-03T01:00:00+03:00"), "Date, value ahead of UTC");
    }

    [Fact]
    public void On_SQLite_the_query_runs_and_finds_the_same_rows()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");

        connection.Open();

        using var db = new UtcValueContext(new DbContextOptionsBuilder<UtcValueContext>().UseSqlite(connection).Options);

        db.Database.EnsureCreated();
        db.Rows.AddRange(Seed.Select(r => new UtcValueRow { Id = r.Id, At = r.At, MaybeAt = r.MaybeAt }));
        db.SaveChanges();

        DateTime low = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);

        using IDisposable _ = DwDates.Use(Utc());

        Assert.Equal(
            Seed.Where(r => r.At > low).Select(r => r.Id),
            db.Rows.Where(Where("At", DataType.DateTime, Operator.GreaterThan, "2026-09-01T12:00:00Z")).OrderBy(r => r.Id).Select(r => r.Id).ToList());

        Assert.Equal(
            Seed.Where(r => r.MaybeAt != null && r.MaybeAt <= low.AddHours(4)).Select(r => r.Id),
            db.Rows.Where(Where("MaybeAt", DataType.DateTime, Operator.LessThanOrEqual, "2026-09-01T19:00:00+03:00")).OrderBy(r => r.Id).Select(r => r.Id).ToList());
    }

    [Fact]
    public void Validation_and_the_builder_read_a_local_value_the_same_way()
    {
        // Half past midnight on the first day there is: with its offset it is an instant before the calendar on
        // a host ahead of UTC, which no reader can hold. Validation has to say so, not leave it to the builder.
        var edge = new DateTime(1, 1, 1, 0, 30, 0, DateTimeKind.Local);
        Condition condition = new() { Sort = 1, Field = "At", DataType = DataType.DateTime, Operator = Operator.GreaterThan, Values = new() { edge } };

        using IDisposable _ = DwDates.Use(Utc());

        string Outcome(Action act)
        {
            try
            {
                act();

                return "accepted";
            }
            catch (LogicException refused)
            {
                return refused.Message;
            }
        }

        string validated = Outcome(() => Validator.ValidateValues(condition, typeof(UtcValueRow), "At"));
        string built = Outcome(() => Seed.AsQueryable().Where(new ConditionGroup { Connector = Connector.And, Conditions = new() { condition } }).ToList());

        Assert.Equal(validated, built);

        // An ordinary local value passes both.
        condition.Values = new() { new DateTime(2026, 9, 1, 15, 0, 0, DateTimeKind.Local) };

        Assert.Equal("accepted", Outcome(() => Validator.ValidateValues(condition, typeof(UtcValueRow), "At")));
    }

    [Fact]
    public void A_scope_inside_a_scope_gives_the_outer_one_back()
    {
        Assert.False(DwDates.Options.UtcDateTime);

        using (DwDates.Use(Utc()))
        {
            using (DwDates.Use(new DwDateOptions()))
            {
                Assert.False(DwDates.Options.UtcDateTime);
            }

            Assert.True(DwDates.Options.UtcDateTime);
        }

        Assert.False(DwDates.Options.UtcDateTime);
    }

    [Fact]
    public void Undeclared_the_literal_and_the_rows_are_what_they_always_were()
    {
        IQueryable<UtcValueRow> rows = Seed.AsQueryable();

        // Wall-clock reading: the text with no zone compares the clock, whatever kind the stored value has.
        Assert.Equal(
            Seed.Where(r => r.At > new DateTime(2026, 9, 1, 12, 0, 0)).Select(r => r.Id),
            rows.Where(Where("At", DataType.DateTime, Operator.GreaterThan, "2026-09-01T12:00:00")).Select(r => r.Id));

        Assert.Equal("2026-09-01T12:00:00.0000000", DateValue.Read("2026-09-01T12:00:00", typeof(DateTime), "At"));
    }
}
