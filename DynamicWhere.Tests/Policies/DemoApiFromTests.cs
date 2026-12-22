using System.Net;
using System.Text;
using System.Text.Json;
using DynamicWhere.API.Data;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// The demo's <c>FromTestController</c> as a front end calls it: a JSON request posted to one endpoint, on
/// the demo's own model and seed against a real PostgreSQL, the way <see cref="DemoApi350Tests"/> runs the
/// self-asserting scenarios.
/// </summary>
/// <remarks>
/// Each answer is checked against a query written directly on the same database rather than against a
/// <c>success</c> flag, so what is proved is the wire: the JSON name <c>from</c>, the status a refusal
/// travels under and the rows that come back.
/// </remarks>
[Collection("PolicyEndpoints")]
public sealed class DemoApiFromTests : IClassFixture<DemoApiFixture>
{
    private readonly DemoApiFixture _demo;

    public DemoApiFromTests(DemoApiFixture demo) => _demo = demo;

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string path, string json)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        HttpResponseMessage response = await _demo.Host.GetTestClient().SendAsync(request);
        string body = await response.Content.ReadAsStringAsync();

        return (response.StatusCode, JsonDocument.Parse(body).RootElement.Clone());
    }

    private async Task<T> ReadAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        using IServiceScope scope = _demo.Host.Services.CreateScope();

        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task A_posted_filter_reads_the_table_From_names()
    {
        List<Guid> expected = await ReadAsync(db => db.Customers.OrderBy(c => c.Id).Select(c => c.Id).ToListAsync());

        var (status, body) = await PostAsync(
            "/api/FromTest/filter?getQueryString=true",
            """{"from":"customers","selects":["Id","FirstName"],"orders":[{"sort":1,"field":"Id","direction":0}]}""");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, body.GetProperty("totalCount").GetInt32());
        Assert.Equal(expected, body.GetProperty("data").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).ToList());
        Assert.Contains("FROM \"Customers\"", body.GetProperty("queryString").GetString());
    }

    [Fact]
    public async Task A_posted_filter_joins_another_source_of_the_same_dictionary()
    {
        var expected = await ReadAsync(db => db.Orders
            .OrderBy(o => o.Id)
            .Select(o => new { o.Id, o.Customer!.FirstName })
            .ToListAsync());

        var (status, body) = await PostAsync(
            "/api/FromTest/filter?getQueryString=true",
            """
            {"from":"Orders",
             "joins":[{"sort":1,"type":1,"target":"Customers","alias":"c","on":[{"leftField":"CustomerId","rightField":"Id"}]}],
             "selects":["Id","c.FirstName"],
             "orders":[{"sort":1,"field":"Id","direction":0}]}
            """);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, body.GetProperty("totalCount").GetInt32());

        List<JsonElement> rows = body.GetProperty("data").EnumerateArray().ToList();

        Assert.Equal(expected.Count, rows.Count);

        for (int i = 0; i < rows.Count; i++)
        {
            Assert.Equal(expected[i].Id, rows[i].GetProperty("id").GetGuid());
            Assert.Equal(expected[i].FirstName, rows[i].GetProperty("c").GetProperty("firstName").GetString());
        }

        Assert.Contains("LEFT JOIN \"Customers\"", body.GetProperty("queryString").GetString());
    }

    [Fact]
    public async Task A_posted_summary_groups_the_table_From_names()
    {
        var expected = await ReadAsync(db => db.Orders
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Total = g.Sum(o => o.TotalAmount) })
            .ToListAsync());

        var (status, body) = await PostAsync(
            "/api/FromTest/summary",
            """
            {"from":"ORDERS",
             "groupBy":{"fields":["Status"],
                        "aggregateBy":[{"alias":"Count","aggregator":0},{"alias":"Total","field":"TotalAmount","aggregator":2}]}}
            """);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, body.GetProperty("totalCount").GetInt32());

        foreach (JsonElement row in body.GetProperty("data").EnumerateArray())
        {
            var match = Assert.Single(expected, e => (int)e.Status == row.GetProperty("status").GetInt32());

            Assert.Equal(match.Count, row.GetProperty("count").GetInt32());
            Assert.Equal(match.Total, row.GetProperty("total").GetDecimal());
        }
    }

    [Fact]
    public async Task A_posted_segment_reads_the_table_From_names()
    {
        List<Guid> expected = await ReadAsync(db => db.Products
            .Where(p => p.Price > 1000m)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToListAsync());

        int all = await ReadAsync(db => db.Products.CountAsync());

        var (status, body) = await PostAsync(
            "/api/FromTest/segment",
            """
            {"from":"Products",
             "conditionSets":[{"sort":1,"conditionGroup":{"conditions":[{"field":"Price","dataType":2,"operator":20,"values":[1000]}]}}],
             "orders":[{"sort":1,"field":"Id","direction":0}]}
            """);

        Assert.Equal(HttpStatusCode.OK, status);

        // The condition has to leave some products out, or it proves nothing about the segment.
        Assert.InRange(expected.Count, 1, all - 1);
        Assert.Equal(expected.Count, body.GetProperty("totalCount").GetInt32());
        Assert.Equal(expected, body.GetProperty("data").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).ToList());
    }

    [Fact]
    public async Task A_posted_guarded_filter_scopes_and_masks_the_table_From_names()
    {
        var expected = await ReadAsync(db => db.Employees
            .Where(e => e.IsActive && e.Department == "Engineering")
            .Select(e => new { e.Id, e.Email })
            .ToListAsync());

        int everyEngineer = await ReadAsync(db => db.Employees.CountAsync(e => e.Department == "Engineering"));

        // The caller is the endpoint's own. A tenant and a role in the query string are not read, so
        // sending another caller's changes nothing.
        foreach (string path in new[] { "/api/FromTest/policy/filter", "/api/FromTest/policy/filter?tenantId=other&role=admin" })
        {
            var (status, body) = await PostAsync(
                path,
                """
                {"from":"employee",
                 "conditionGroup":{"conditions":[{"field":"Department","dataType":0,"operator":0,"values":["Engineering"]}]},
                 "selects":["Id","Email"]}
                """);

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.True(everyEngineer > expected.Count, "The seed has to hold an inactive engineer for the forced predicate to show.");
            Assert.Equal(expected.Count, body.GetProperty("totalCount").GetInt32());

            foreach (JsonElement row in body.GetProperty("data").EnumerateArray())
            {
                var match = Assert.Single(expected, e => e.Id == row.GetProperty("id").GetGuid());
                string shown = row.GetProperty("email").GetString()!;

                Assert.NotEqual(match.Email, shown);
                Assert.Contains("*", shown);
            }
        }
    }

    [Theory]
    [InlineData("/api/FromTest/filter", """{"selects":["Id"]}""", HttpStatusCode.BadRequest, "FromMustHasValidSource")]
    [InlineData("/api/FromTest/filter", """{"from":"Employee"}""", HttpStatusCode.BadRequest, "FromSource[Employee]NotFound")]
    [InlineData("/api/FromTest/summary", """{"from":"Nope","groupBy":{"fields":["Status"]}}""", HttpStatusCode.BadRequest, "FromSource[Nope]NotFound")]
    [InlineData("/api/FromTest/segment", """{"conditionSets":[]}""", HttpStatusCode.BadRequest, "FromMustHasValidSource")]
    [InlineData("/api/FromTest/policy/filter", """{"from":"Employee","selects":["Id"]}""", HttpStatusCode.Forbidden, "RequiredFilterMissing")]
    [InlineData("/api/FromTest/policy/filter", """{"selects":["Id"]}""", HttpStatusCode.BadRequest, "FromMustHasValidSource")]
    public async Task A_posted_refusal_carries_its_code(string path, string json, HttpStatusCode expected, string error)
    {
        var (status, body) = await PostAsync(path, json);

        Assert.Equal(expected, status);
        Assert.Equal(error, body.GetProperty("error").GetString());
    }
}
