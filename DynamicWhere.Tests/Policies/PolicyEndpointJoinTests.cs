using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Policies.AspNetCore;
using DynamicWhere.ex.Policies.Storage;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// Drives the administrative HTTP endpoints (<c>/dw-policies/schema</c>, <c>/explain</c>,
/// <c>/rules</c>, and <c>/simulate</c>) for dynamic <c>JOIN</c> features, <c>PolicyFeature.Join</c>,
/// <c>[DwNoJoin]</c>, and multi-entity simulation over a real ASP.NET Core request pipeline.
/// </summary>
[Collection("PolicyEndpoints")]
public class PolicyEndpointJoinTests
{
    private static Task<IHost> HostAsync(IDwPolicyWritableStore? store = null) =>
        PolicyEndpointHost.StartAsync(store);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    private static Task<HttpResponseMessage> SimulateAsync(IHost host, string entity, Filter filter) =>
        host.GetTestClient().PostAsJsonAsync("/dw-policies/simulate", new SimulateRequest(entity, filter));

    [Fact]
    public async Task Schema_exposes_canJoin_per_field_across_join_entities()
    {
        using IHost host = await HostAsync();
        HttpClient client = host.GetTestClient();

        JsonElement invoiceSchema = await JsonAsync(await client.PostAsJsonAsync(
            "/dw-policies/schema",
            new { entity = PolicyBootstrap.JoinInvoiceName }));

        JsonElement uploadField = invoiceSchema.GetProperty("fields").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "UploadId");
        Assert.True(uploadField.GetProperty("canJoin").GetBoolean());

        JsonElement restrictedField = invoiceSchema.GetProperty("fields").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "RestrictedUploadId");
        Assert.False(restrictedField.GetProperty("canJoin").GetBoolean());

        JsonElement uploadSchema = await JsonAsync(await client.PostAsJsonAsync(
            "/dw-policies/schema",
            new { entity = PolicyBootstrap.JoinUploadName }));

        JsonElement aliasedFile = uploadSchema.GetProperty("fields").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "FileName");
        Assert.Equal("batch_file", aliasedFile.GetProperty("name").GetString());
        Assert.True(aliasedFile.GetProperty("canJoin").GetBoolean());

        JsonElement secretJoin = uploadSchema.GetProperty("fields").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "SecretJoinCode");
        Assert.False(secretJoin.GetProperty("canJoin").GetBoolean());
    }

    [Fact]
    public async Task Explain_includes_Join_feature_and_marks_DwNoJoin_as_sealed_denial()
    {
        using IHost host = await HostAsync();
        HttpClient client = host.GetTestClient();

        JsonElement restrictedResp = await JsonAsync(await client.PostAsJsonAsync(
            "/dw-policies/explain",
            new { entity = PolicyBootstrap.JoinInvoiceName, field = "RestrictedUploadId" }));

        JsonElement restricted = restrictedResp.EnumerateArray().Single();
        Assert.True(restricted.GetProperty("isSealed").GetBoolean());

        List<JsonElement> features = restricted.GetProperty("features").EnumerateArray().ToList();
        Assert.Equal(7, features.Count);

        JsonElement joinExplain = features.Single(f => f.GetProperty("feature").GetString() == "Join");
        Assert.Equal("Deny", joinExplain.GetProperty("effect").GetString());
        Assert.Equal("SealedAttribute", joinExplain.GetProperty("level").GetString());

        JsonElement openResp = await JsonAsync(await client.PostAsJsonAsync(
            "/dw-policies/explain",
            new { entity = PolicyBootstrap.JoinInvoiceName, field = "UploadId" }));

        JsonElement openJoin = openResp.EnumerateArray().Single()
            .GetProperty("features").EnumerateArray()
            .Single(f => f.GetProperty("feature").GetString() == "Join");
        Assert.Equal("Allow", openJoin.GetProperty("effect").GetString());
    }

    [Fact]
    public async Task Rules_endpoints_accept_Join_feature_rules_and_refuse_overrides_on_sealed_DwNoJoin()
    {
        var store = new InMemoryPolicyStore();
        using IHost host = await HostAsync(store);
        HttpClient client = host.GetTestClient();

        // 1. Upsert a dynamic rule denying Join on open UploadId.
        HttpResponseMessage createResp = await client.PostAsJsonAsync(
            "/dw-policies/rules",
            new
            {
                subjectKind = "Role",
                subjectKey = "Analyst",
                entityType = typeof(EpJoinInvoice).FullName,
                fieldPath = "UploadId",
                features = "Join",
                effect = "Deny",
                priority = 10
            });

        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        JsonElement created = await JsonAsync(createResp);
        Guid id = created.GetProperty("id").GetGuid();
        Assert.Equal("Join", created.GetProperty("features").GetString());
        Assert.Equal("Deny", created.GetProperty("effect").GetString());

        // 2. Listing rules reports the Join feature over HTTP.
        JsonElement listed = await JsonAsync(await client.GetAsync("/dw-policies/rules?subject=Role:Analyst"));
        Assert.Contains(
            listed.EnumerateArray(),
            r => r.GetProperty("id").GetGuid() == id && r.GetProperty("features").GetString() == "Join");

        // 3. Delete rule cleanly.
        HttpResponseMessage delResp = await client.DeleteAsync($"/dw-policies/rules/{id}");
        Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);

        // 4. Attempting to grant Join on a sealed [DwNoJoin] field is refused with 400 BadRequest.
        HttpResponseMessage sealedAttempt = await client.PostAsJsonAsync(
            "/dw-policies/rules",
            new
            {
                subjectKind = "Global",
                entityType = typeof(EpJoinInvoice).FullName,
                fieldPath = "RestrictedUploadId",
                features = "Join",
                effect = "Allow"
            });

        Assert.Equal(HttpStatusCode.BadRequest, sealedAttempt.StatusCode);
    }

    [Fact]
    public async Task Simulate_sanitizes_multi_entity_join_filter_canonicalizing_aliases_dropping_denied_fields_and_injecting_forced_where()
    {
        using IHost host = await HostAsync();

        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = PolicyBootstrap.JoinUploadName,
                    Alias = "upload",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "UploadId", RightField = "Id" }
                    }
                }
            },
            Selects = new List<string>
            {
                "InvoiceCode",
                "upload.batch_file",
                "upload.InternalSecret" // [DwNoSelect] -> dropped in convenience tier
            },
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions = new List<Condition>
                {
                    new()
                    {
                        Sort = 1,
                        Field = "upload.batch_file",
                        DataType = DataType.Text,
                        Operator = Operator.Contains,
                        Values = new List<object> { "payroll" }
                    }
                }
            },
            Orders = new List<OrderBy>
            {
                new() { Sort = 1, Field = "upload.OperatorEmail", Direction = Direction.Ascending }, // [DwNoOrder] -> dropped
                new() { Sort = 2, Field = "upload.batch_file", Direction = Direction.Descending }
            }
        };

        JsonElement body = await JsonAsync(await SimulateAsync(host, PolicyBootstrap.JoinInvoiceName, filter));

        Assert.True(body.GetProperty("wouldRun").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("refusal").ValueKind);

        JsonElement sanitized = body.GetProperty("filter");

        // Joined alias canonicalized and [DwNoSelect] dropped.
        List<string?> selects = sanitized.GetProperty("selects").EnumerateArray().Select(s => s.GetString()).ToList();
        Assert.Equal(new[] { "InvoiceCode", "upload.FileName" }, selects);

        // [DwNoOrder] on upload.OperatorEmail dropped; upload.batch_file canonicalized to upload.FileName.
        List<JsonElement> orders = sanitized.GetProperty("orders").EnumerateArray().ToList();
        Assert.Single(orders);
        Assert.Equal("upload.FileName", orders[0].GetProperty("field").GetString());

        // [DwForceWhere] on EpJoinInvoice.IsActive injected alongside canonicalized upload.FileName condition.
        string filterJson = sanitized.GetProperty("conditionGroup").GetRawText();
        Assert.Contains("IsActive", filterJson);
        Assert.Contains("upload.FileName", filterJson);
    }

    [Fact]
    public async Task Simulate_reports_FieldDeniedForJoin_and_CapExceeded_refusals_over_wire()
    {
        using IHost host = await HostAsync();

        // 1. Left key denied by [DwNoJoin]
        var deniedLeft = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = PolicyBootstrap.JoinUploadName,
                    Alias = "upload",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "RestrictedUploadId", RightField = "Id" }
                    }
                }
            }
        };

        JsonElement leftBody = await JsonAsync(await SimulateAsync(host, PolicyBootstrap.JoinInvoiceName, deniedLeft));
        Assert.False(leftBody.GetProperty("wouldRun").GetBoolean());
        Assert.Equal("FieldDeniedForJoin", leftBody.GetProperty("refusal").GetProperty("code").GetString());
        Assert.Equal("Join", leftBody.GetProperty("refusal").GetProperty("feature").GetString());

        // 2. Right key denied by [DwNoJoin]
        var deniedRight = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = PolicyBootstrap.JoinUploadName,
                    Alias = "upload",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "InvoiceCode", RightField = "SecretJoinCode" }
                    }
                }
            }
        };

        JsonElement rightBody = await JsonAsync(await SimulateAsync(host, PolicyBootstrap.JoinInvoiceName, deniedRight));
        Assert.False(rightBody.GetProperty("wouldRun").GetBoolean());
        Assert.Equal("FieldDeniedForJoin", rightBody.GetProperty("refusal").GetProperty("code").GetString());
        Assert.Equal("SecretJoinCode", rightBody.GetProperty("refusal").GetProperty("field").GetString());

        // 3. Exceeding DwCaps.MaxJoins (default 5)
        var tooManyJoins = new Filter
        {
            Joins = Enumerable.Range(1, 6).Select(i => new JoinBy
            {
                Sort = i,
                Type = JoinType.Left,
                Target = PolicyBootstrap.JoinUploadName,
                Alias = $"u{i}",
                On = new List<JoinCondition> { new() { LeftField = "UploadId", RightField = "Id" } }
            }).ToList()
        };

        JsonElement capBody = await JsonAsync(await SimulateAsync(host, PolicyBootstrap.JoinInvoiceName, tooManyJoins));
        Assert.False(capBody.GetProperty("wouldRun").GetBoolean());
        Assert.Equal("CapExceeded", capBody.GetProperty("refusal").GetProperty("code").GetString());
        Assert.Equal("None", capBody.GetProperty("refusal").GetProperty("feature").GetString());
    }

    [Theory]
    [InlineData("""{"entity":"join-invoice","filter":{"joins":[null]}}""")]
    [InlineData("""{"entity":"join-invoice","filter":{"joins":[{"sort":1,"type":1,"target":"non-existent","alias":"u","on":[{"leftField":"UploadId","rightField":"Id"}]}]}}""")]
    [InlineData("""{"entity":"join-invoice","filter":{"joins":[{"sort":1,"type":1,"target":"join-upload","alias":"np","on":[{"leftField":"UploadId","rightField":"Id"}]}]}}""")]
    [InlineData("""{"entity":"join-invoice","filter":{"joins":[{"sort":1,"type":1,"target":"join-upload","alias":"u","on":[{"leftField":"InvoiceCode","rightField":"Id"}]}]}}""")]
    public async Task Simulate_turns_malformed_join_clauses_into_400_BadRequest_never_500(string rawPayload)
    {
        using IHost host = await HostAsync();
        HttpClient client = host.GetTestClient();

        using var content = new StringContent(rawPayload, Encoding.UTF8, "application/json");
        HttpResponseMessage resp = await client.PostAsync("/dw-policies/simulate", content);

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        JsonElement body = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement;
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("error").GetString()));
    }
}
