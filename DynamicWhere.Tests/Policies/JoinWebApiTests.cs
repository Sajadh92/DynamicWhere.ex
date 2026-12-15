using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.AspNetCore;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Audit;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DynamicWhere.Tests.Policies;

// ============================================================================
// Self-contained Web API Test Entities, DbContext, Audit Sink & Controller
// ============================================================================

public class WebPayment
{
    public long Id { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal NetAmount { get; set; }
    public long? UploadId { get; set; }
    public int? ShortRegionCode { get; set; }
    public Guid? CorrelationId { get; set; }
    public string? CompositeCodeA { get; set; }
    public int? CompositeCodeB { get; set; }

    [DwNoJoin]
    public long? SecretUploadKey { get; set; }
}

public class WebUpload
{
    public long Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int TotalRecords { get; set; }
    public bool IsVerified { get; set; }
    public long? FundingAccountId { get; set; }
    public Guid CorrelationId { get; set; }
}

public class WebFundingAccount
{
    public long Id { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string BankName { get; set; } = string.Empty;
}

public class WebPartnerLink
{
    public int Id { get; set; }
    public string? CodeA { get; set; }
    public int? CodeB { get; set; }
    public string PartnerName { get; set; } = string.Empty;
}

public class WebStaffNode
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? ManagerId { get; set; }
}

public class WebUploadSummaryDto
{
    public long UploadKey { get; set; }
    public string Label { get; set; } = string.Empty;
    public int RecordCount { get; set; }
}

[DwEntity(RequirePolicy = true)]
public class WebGuardedUpload
{
    public long Id { get; set; }

    [DwForceWhere(Operator.Equal, ContextValue = "TenantId")]
    [DwNoWhere]
    public int TenantId { get; set; }

    [DwAlias("upload_file")]
    public string FileName { get; set; } = string.Empty;

    [DwAlias("Status")]
    public string DuplicateStatusAlias { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    [DwMask(MaskStrategy.Fixed, Text = "[REDACTED]")]
    [DwAudit]
    public string SecretIban { get; set; } = string.Empty;

    [DwNoSelect]
    [DwNoWhere]
    [DwNoOrder]
    public string InternalSecret { get; set; } = string.Empty;

    [DwGeneralize(GeneralizeMode.Round, Step = 10, AllowAggregate = true, MinGroupSize = 2)]
    public int Fee { get; set; }

    [DwCost(60)]
    public string HeavyBlob { get; set; } = string.Empty;
}

[DwEntity(RequirePolicy = true)]
public class WebRequireWhereLedger
{
    public long Id { get; set; }

    [DwRequireWhere(Operators = new[] { Operator.Equal, Operator.IsNull })]
    public string FiscalYear { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
}

public sealed class WebJoinDbContext : DbContext
{
    public WebJoinDbContext(DbContextOptions<WebJoinDbContext> options) : base(options) { }

    public DbSet<WebPayment> Payments => Set<WebPayment>();
    public DbSet<WebUpload> Uploads => Set<WebUpload>();
    public DbSet<WebFundingAccount> FundingAccounts => Set<WebFundingAccount>();
    public DbSet<WebPartnerLink> PartnerLinks => Set<WebPartnerLink>();
    public DbSet<WebStaffNode> StaffNodes => Set<WebStaffNode>();
    public DbSet<WebGuardedUpload> GuardedUploads => Set<WebGuardedUpload>();
    public DbSet<WebRequireWhereLedger> RequireWhereLedgers => Set<WebRequireWhereLedger>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WebPayment>().Property(p => p.NetAmount).HasConversion<double>();
    }
}

public sealed class RecordingWebAuditSink : IDwAuditSink
{
    public ConcurrentQueue<DwAuditEvent> Events { get; } = new();

    public ValueTask WriteAsync(DwAuditEvent auditEvent, CancellationToken ct = default)
    {
        Events.Enqueue(auditEvent);
        return ValueTask.CompletedTask;
    }
}

[ApiController]
[Route("api/web-joins")]
public sealed class WebJoinsTestController : ControllerBase
{
    private readonly WebJoinDbContext _db;

    public WebJoinsTestController(WebJoinDbContext db)
    {
        _db = db;
    }

    private IReadOnlyDictionary<string, IQueryable> UnguardedSources() =>
        new Dictionary<string, IQueryable>
        {
            ["Uploads"] = _db.Uploads.AsNoTracking(),
            ["FundingAccounts"] = _db.FundingAccounts.AsNoTracking(),
            ["PartnerLinks"] = _db.PartnerLinks.AsNoTracking(),
            ["StaffNodes"] = _db.StaffNodes.AsNoTracking(),
            ["GuardedUploads"] = _db.GuardedUploads.AsNoTracking(),
            ["UploadSummaries"] = _db.Uploads.AsNoTracking().Select(u => new WebUploadSummaryDto
            {
                UploadKey = u.Id,
                Label = u.FileName,
                RecordCount = u.TotalRecords
            })
        };

    private IReadOnlyDictionary<string, IQueryable> GuardedSources() =>
        new Dictionary<string, IQueryable>
        {
            ["GuardedUploads"] = _db.GuardedUploads,
            ["FundingAccounts"] = _db.FundingAccounts,
            ["RequireWhereLedgers"] = _db.RequireWhereLedgers
        };

    [HttpPost("payments/filter-dynamic")]
    public async Task<IActionResult> FilterPaymentsDynamic([FromBody] Filter filter, CancellationToken ct)
    {
        try
        {
            FilterResult<dynamic> res = await _db.Payments.AsNoTracking()
                .ToListAsyncDynamic(filter, UnguardedSources(), ct);
            return Ok(res);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                code = ex.ErrorCode.ToString(),
                field = ex.FieldPath,
                feature = ex.Feature.ToString(),
                error = ex.Message
            });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("payments/filter-typed")]
    public async Task<IActionResult> FilterPaymentsTyped([FromBody] Filter filter, CancellationToken ct)
    {
        try
        {
            FilterResult<WebPayment> res = await _db.Payments.AsNoTracking()
                .ToListAsync(filter, UnguardedSources(), ct);
            return Ok(res);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("payments/summary")]
    public async Task<IActionResult> SummarizePayments([FromBody] Summary summary, CancellationToken ct)
    {
        try
        {
            SummaryResult res = await _db.Payments.AsNoTracking()
                .ToListAsync(summary, UnguardedSources(), ct);
            return Ok(res);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("staff/self-join")]
    public async Task<IActionResult> FilterStaffSelfJoin([FromBody] Filter filter, CancellationToken ct)
    {
        try
        {
            FilterResult<dynamic> res = await _db.StaffNodes.AsNoTracking()
                .ToListAsyncDynamic(filter, UnguardedSources(), ct);
            return Ok(res);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("in-memory/filter-dynamic")]
    public IActionResult FilterInMemory([FromBody] Filter filter)
    {
        try
        {
            List<WebPayment> payments = _db.Payments.AsNoTracking().ToList();
            var memSources = new Dictionary<string, IQueryable>
            {
                ["Uploads"] = _db.Uploads.AsNoTracking().ToList().AsQueryable(),
                ["FundingAccounts"] = _db.FundingAccounts.AsNoTracking().ToList().AsQueryable()
            };

            FilterResult<dynamic> res = payments.ToListDynamic(filter, memSources);
            return Ok(res);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("in-memory/summary")]
    public IActionResult SummarizeInMemory([FromBody] Summary summary)
    {
        try
        {
            List<WebPayment> payments = _db.Payments.AsNoTracking().ToList();
            var memSources = new Dictionary<string, IQueryable>
            {
                ["Uploads"] = _db.Uploads.AsNoTracking().ToList().AsQueryable()
            };

            SummaryResult res = payments.ToList(summary, memSources);
            return Ok(res);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("guarded/filter-dynamic")]
    public async Task<IActionResult> FilterGuarded([FromBody] Filter filter, CancellationToken ct)
    {
        (DwPolicyContext ctx, DwPolicyOptions opts, PolicyResolver resolver) = BuildGuardedPosture();

        try
        {
            FilterResult<dynamic> res = await _db.Payments
                .ApplyPolicy(ctx, opts, resolver)
                .ToListAsyncDynamic(filter, GuardedSources(), ct);
            return Ok(res);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                code = ex.ErrorCode.ToString(),
                field = ex.FieldPath,
                feature = ex.Feature.ToString(),
                error = ex.Message
            });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("guarded/summary")]
    public async Task<IActionResult> SummarizeGuarded([FromBody] Summary summary, CancellationToken ct)
    {
        (DwPolicyContext ctx, DwPolicyOptions opts, PolicyResolver resolver) = BuildGuardedPosture();

        try
        {
            SummaryResult res = await _db.Payments
                .ApplyPolicy(ctx, opts, resolver)
                .ToListAsync(summary, GuardedSources(), ct);
            return Ok(res);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                code = ex.ErrorCode.ToString(),
                field = ex.FieldPath,
                feature = ex.Feature.ToString(),
                error = ex.Message
            });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private (DwPolicyContext Context, DwPolicyOptions Options, PolicyResolver Resolver) BuildGuardedPosture()
    {
        int tenantId = int.TryParse(Request.Headers["X-Tenant-Id"], out int parsedTenant) ? parsedTenant : 1;
        DwTier tier = Enum.TryParse(Request.Headers["X-Tier"], ignoreCase: true, out DwTier parsedTier)
            ? parsedTier
            : DwTier.Convenience;
        int maxJoins = int.TryParse(Request.Headers["X-Max-Joins"], out int parsedMaxJoins) ? parsedMaxJoins : 5;
        int maxCost = int.TryParse(Request.Headers["X-Max-Cost"], out int parsedMaxCost) ? parsedMaxCost : 100;

        DwPolicyContext ctx = new DwPolicyContext()
            .WithSubject(DwSubjectKind.User, "api-user-1")
            .WithValue("TenantId", tenantId);
        ctx.MarkPrepared();

        // Store on HttpContext.Features so UseDwPolicyAudit() drains recorded events after the HTTP response!
        HttpContext.Features.Set(ctx);

        var opts = new DwPolicyOptions
        {
            Tier = tier,
            IncludeTraceInResult = true
        };
        opts.Caps.MinGroupSize = 1;
        opts.Caps.MaxJoins = maxJoins;
        opts.Caps.MaxQueryCost = maxCost;

        opts.Entities.Expose<WebPayment>("Payments");
        opts.Entities.Expose<WebGuardedUpload>("GuardedUploads");
        opts.Entities.Expose<WebFundingAccount>("FundingAccounts");
        opts.Entities.Expose<WebRequireWhereLedger>("RequireWhereLedgers");

        var resolver = new PolicyResolver(new IDwPolicyProvider[] { new AttributePolicyProvider() });
        return (ctx, opts, resolver);
    }
}

// ============================================================================
// End-to-End Wire-Level HTTP Web API Tests for Dynamic JOIN
// ============================================================================

/// <summary>
/// Full HTTP pipeline integration tests for dynamic <c>JOIN</c> across ASP.NET Core MVC model binding,
/// <c>System.Text.Json</c> (<c>JsonElement</c> values, <c>JsonStringEnumConverter</c>, <c>ExpandoObject</c>
/// nested dictionary serialization), EF Core SQLite execution, in-memory <c>IEnumerable&lt;T&gt;</c>
/// execution, multi-tenant <c>ApplyPolicy</c> scoping/masking, and <c>UseDwPolicyAudit</c> middleware draining.
/// </summary>
public sealed class JoinWebApiTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private IHost _host = null!;
    private HttpClient _client = null!;
    private RecordingWebAuditSink _auditSink = null!;

    private static readonly Guid SharedGuid = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        _auditSink = new RecordingWebAuditSink();

        _host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddSingleton<IDwAuditSink>(_auditSink);
                    services.AddDbContext<WebJoinDbContext>(o => o.UseSqlite(_connection));
                    services.AddControllers()
                        .AddApplicationPart(typeof(WebJoinsTestController).Assembly)
                        .AddJsonOptions(json =>
                        {
                            json.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                            json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                        });
                })
                .Configure(app =>
                {
                    app.UseDwPolicyAudit();
                    app.UseRouting();
                    app.UseEndpoints(endpoints => endpoints.MapControllers());
                }))
            .StartAsync();

        _client = _host.GetTestClient();

        using IServiceScope scope = _host.Services.CreateScope();
        WebJoinDbContext db = scope.ServiceProvider.GetRequiredService<WebJoinDbContext>();
        await db.Database.EnsureCreatedAsync();
        SeedDatabase(db);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _host.StopAsync();
        _host.Dispose();
        await _connection.DisposeAsync();
    }

    private static void SeedDatabase(WebJoinDbContext db)
    {
        db.FundingAccounts.AddRange(
            new WebFundingAccount { Id = 100, AccountNumber = "IQ-001", BankName = "Rafidain" },
            new WebFundingAccount { Id = 200, AccountNumber = "AE-002", BankName = "Emirates NBD" });

        db.Uploads.AddRange(
            new WebUpload
            {
                Id = 10,
                FileName = "payroll_jan.csv",
                Status = "Approved",
                TotalRecords = 120,
                IsVerified = true,
                FundingAccountId = 100,
                CorrelationId = SharedGuid
            },
            new WebUpload
            {
                Id = 20,
                FileName = "vendor_feb.csv",
                Status = "Draft",
                TotalRecords = 30,
                IsVerified = false,
                FundingAccountId = null,
                CorrelationId = Guid.Parse("11111111-2222-3333-4444-555555555555")
            });

        db.PartnerLinks.AddRange(
            new WebPartnerLink { Id = 1, CodeA = "GOV", CodeB = 10, PartnerName = "Ministry-A" },
            new WebPartnerLink { Id = 2, CodeA = "GOV", CodeB = null, PartnerName = "Null-Half-Link" });

        db.StaffNodes.AddRange(
            new WebStaffNode { Id = 1, Name = "Mustafa (CEO)", ManagerId = null },
            new WebStaffNode { Id = 2, Name = "Ali (Lead)", ManagerId = 1 },
            new WebStaffNode { Id = 3, Name = "Sara (Dev)", ManagerId = 2 });

        db.GuardedUploads.AddRange(
            new WebGuardedUpload
            {
                Id = 10,
                TenantId = 1,
                FileName = "tenant1_payroll.csv",
                Status = "Posted",
                DuplicateStatusAlias = "AliasDup1",
                SecretIban = "IQ99SECRET111",
                InternalSecret = "TOP-SECRET-1",
                Fee = 24,
                HeavyBlob = "B1"
            },
            new WebGuardedUpload
            {
                Id = 11,
                TenantId = 1,
                FileName = "tenant1_bonus.csv",
                Status = "Posted",
                DuplicateStatusAlias = "AliasDup1b",
                SecretIban = "IQ99SECRET112",
                InternalSecret = "TOP-SECRET-1B",
                Fee = 21, // Rounds to 20 (same bucket as 24 with Step = 10 -> triggers AmbiguousGroupKey when grouped!)
                HeavyBlob = "B1B"
            },
            new WebGuardedUpload
            {
                Id = 20,
                TenantId = 2,
                FileName = "tenant2_secret.csv",
                Status = "Posted",
                DuplicateStatusAlias = "AliasDup2",
                SecretIban = "AE88SECRET222",
                InternalSecret = "TOP-SECRET-2",
                Fee = 58,
                HeavyBlob = "B2"
            });

        db.RequireWhereLedgers.AddRange(
            new WebRequireWhereLedger { Id = 100, FiscalYear = "2026", Title = "FY26 Ledger" },
            new WebRequireWhereLedger { Id = 200, FiscalYear = "2025", Title = "FY25 Ledger" });

        db.Payments.AddRange(
            new WebPayment
            {
                Id = 1,
                ReferenceNumber = "PAY-001",
                Status = "Settled",
                NetAmount = 1500m,
                UploadId = 10,
                ShortRegionCode = 100,
                CorrelationId = SharedGuid,
                CompositeCodeA = "GOV",
                CompositeCodeB = 10,
                SecretUploadKey = 10
            },
            new WebPayment
            {
                Id = 2,
                ReferenceNumber = "PAY-002",
                Status = "Settled",
                NetAmount = 2500m,
                UploadId = 10,
                ShortRegionCode = 100,
                CorrelationId = null,
                CompositeCodeA = "GOV",
                CompositeCodeB = null, // Must NOT match WebPartnerLink Id=2 (NULL != NULL)!
                SecretUploadKey = 10
            },
            new WebPayment
            {
                Id = 3,
                ReferenceNumber = "PAY-003",
                Status = "Pending",
                NetAmount = 400m,
                UploadId = 20, // Upload 20 belongs to Tenant 2 in GuardedUploads, and has FundingAccountId = null in Uploads
                ShortRegionCode = 200,
                CompositeCodeA = "PRIV",
                CompositeCodeB = 99
            },
            new WebPayment
            {
                Id = 4,
                ReferenceNumber = "PAY-MANUAL",
                Status = "Draft",
                NetAmount = 100m,
                UploadId = null,
                ShortRegionCode = null
            });

        db.SaveChanges();
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostRawAsync(
        string url,
        string rawJson,
        Dictionary<string, string>? headers = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(rawJson, Encoding.UTF8, "application/json")
        };

        if (headers is not null)
        {
            foreach ((string key, string value) in headers)
            {
                req.Headers.Add(key, value);
            }
        }

        HttpResponseMessage resp = await _client.SendAsync(req);
        string bodyText = await resp.Content.ReadAsStringAsync();
        JsonElement json = string.IsNullOrWhiteSpace(bodyText)
            ? default
            : JsonDocument.Parse(bodyText).RootElement;

        return (resp.StatusCode, json);
    }

    // =========================================================================
    // 1. Wire-Level Multi-Hop Left Join, JsonElement Deserialization & Shapes
    // =========================================================================

    [Fact]
    public async Task Post_raw_json_multi_hop_left_join_preserves_unmatched_null_objects_and_handles_JsonElement_values()
    {
        const string json = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "Uploads",
              "alias": "upload",
              "on": [
                { "leftField": "UploadId", "rightField": "Id" }
              ]
            },
            {
              "sort": 2,
              "type": 1,
              "target": "FundingAccounts",
              "alias": "fa",
              "on": [
                { "leftField": "upload.FundingAccountId", "rightField": "Id" }
              ]
            }
          ],
          "selects": [
            "ReferenceNumber",
            "NetAmount",
            "upload.FileName",
            "upload.TotalRecords",
            "fa.AccountNumber"
          ],
          "conditionGroup": {
            "connector": "Or",
            "conditions": [
              {
                "sort": 1,
                "field": "upload.TotalRecords",
                "dataType": "Number",
                "operator": "GreaterThan",
                "values": [50]
              },
              {
                "sort": 2,
                "field": "upload.FileName",
                "dataType": "Text",
                "operator": "IsNull",
                "values": []
              },
              {
                "sort": 3,
                "field": "upload.IsVerified",
                "dataType": "Boolean",
                "operator": "Equal",
                "values": [false]
              }
            ]
          },
          "orders": [
            { "sort": 1, "field": "Id", "direction": "Ascending" }
          ],
          "page": { "pageNumber": 1, "pageSize": 10 }
        }
        """;

        (HttpStatusCode status, JsonElement body) = await PostRawAsync("/api/web-joins/payments/filter-dynamic", json);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(4, body.GetProperty("totalCount").GetInt32());

        List<JsonElement> rows = body.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(4, rows.Count);

        // Row 0 (PAY-001): matched both upload (10) and funding account (100)
        Assert.Equal("PAY-001", rows[0].GetProperty("referenceNumber").GetString());
        Assert.Equal("payroll_jan.csv", rows[0].GetProperty("upload").GetProperty("fileName").GetString());
        Assert.Equal(120, rows[0].GetProperty("upload").GetProperty("totalRecords").GetInt32());
        Assert.Equal("IQ-001", rows[0].GetProperty("fa").GetProperty("accountNumber").GetString());

        // Row 2 (PAY-003): matched upload (20), but upload.FundingAccountId is null -> fa is null!
        Assert.Equal("PAY-003", rows[2].GetProperty("referenceNumber").GetString());
        Assert.Equal("vendor_feb.csv", rows[2].GetProperty("upload").GetProperty("fileName").GetString());
        Assert.Equal(JsonValueKind.Null, rows[2].GetProperty("fa").ValueKind);

        // Row 3 (PAY-MANUAL): UploadId is null -> both upload and fa are JSON null!
        Assert.Equal("PAY-MANUAL", rows[3].GetProperty("referenceNumber").GetString());
        Assert.Equal(JsonValueKind.Null, rows[3].GetProperty("upload").ValueKind);
        Assert.Equal(JsonValueKind.Null, rows[3].GetProperty("fa").ValueKind);
    }

    [Fact]
    public async Task Post_raw_json_supports_null_selects_and_whole_alias_selects_over_http()
    {
        // 1. selects: null -> returns all root properties plus full nested joined objects
        const string nullSelectsJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "Uploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": null,
          "orders": [{ "sort": 1, "field": "Id", "direction": "Ascending" }]
        }
        """;

        (HttpStatusCode s1, JsonElement b1) = await PostRawAsync("/api/web-joins/payments/filter-dynamic", nullSelectsJson);
        Assert.Equal(HttpStatusCode.OK, s1);
        Assert.Equal(3, b1.GetProperty("totalCount").GetInt32());
        JsonElement first = b1.GetProperty("data")[0];
        Assert.Equal("PAY-001", first.GetProperty("referenceNumber").GetString());
        Assert.Equal("payroll_jan.csv", first.GetProperty("upload").GetProperty("fileName").GetString());

        // 2. Whole-alias select: ["ReferenceNumber", "upload"] on Left Join
        const string wholeAliasJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "Uploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber", "upload"],
          "orders": [{ "sort": 1, "field": "Id", "direction": "Descending" }]
        }
        """;

        (HttpStatusCode s2, JsonElement b2) = await PostRawAsync("/api/web-joins/payments/filter-dynamic", wholeAliasJson);
        Assert.Equal(HttpStatusCode.OK, s2);
        JsonElement unmatchedFirst = b2.GetProperty("data")[0];
        Assert.Equal("PAY-MANUAL", unmatchedFirst.GetProperty("referenceNumber").GetString());
        Assert.Equal(JsonValueKind.Null, unmatchedFirst.GetProperty("upload").ValueKind);
    }

    // =========================================================================
    // 2. Composite Keys (NULL != NULL), Widening/Guid Keys, Self-Join & DTOs
    // =========================================================================

    [Fact]
    public async Task Post_raw_json_composite_join_enforces_sql_null_not_equal_null_and_supports_widening_guid_self_join_and_dto_targets()
    {
        // 1. Composite Left Join: PAY-002 has ("GOV", null) and PartnerLink Id=2 has ("GOV", null) -> must NOT match!
        const string compositeJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "PartnerLinks",
              "alias": "partner",
              "on": [
                { "leftField": "CompositeCodeA", "rightField": "CodeA" },
                { "leftField": "CompositeCodeB", "rightField": "CodeB" }
              ]
            }
          ],
          "selects": ["ReferenceNumber", "partner.PartnerName"],
          "orders": [{ "sort": 1, "field": "Id", "direction": "Ascending" }]
        }
        """;

        (HttpStatusCode sc, JsonElement bc) = await PostRawAsync("/api/web-joins/payments/filter-dynamic", compositeJson);
        Assert.Equal(HttpStatusCode.OK, sc);
        List<JsonElement> compRows = bc.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal("Ministry-A", compRows[0].GetProperty("partner").GetProperty("partnerName").GetString());
        Assert.Equal(JsonValueKind.Null, compRows[1].GetProperty("partner").ValueKind); // PAY-002 stays unmatched!

        // 2. Numeric widening (int? ShortRegionCode -> long Id) + Guid? -> Guid + Projected DTO IQueryable target
        const string wideningDtoGuidJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "FundingAccounts",
              "alias": "fa",
              "on": [{ "leftField": "ShortRegionCode", "rightField": "Id" }]
            },
            {
              "sort": 2,
              "type": "Inner",
              "target": "Uploads",
              "alias": "gu",
              "on": [{ "leftField": "CorrelationId", "rightField": "CorrelationId" }]
            },
            {
              "sort": 3,
              "type": "Left",
              "target": "UploadSummaries",
              "alias": "dto",
              "on": [{ "leftField": "UploadId", "rightField": "UploadKey" }]
            }
          ],
          "selects": ["ReferenceNumber", "fa.BankName", "gu.FileName", "dto.RecordCount"]
        }
        """;

        (HttpStatusCode sw, JsonElement bw) = await PostRawAsync("/api/web-joins/payments/filter-dynamic", wideningDtoGuidJson);
        Assert.Equal(HttpStatusCode.OK, sw);
        Assert.Equal(1, bw.GetProperty("totalCount").GetInt32());
        JsonElement wRow = bw.GetProperty("data")[0];
        Assert.Equal("PAY-001", wRow.GetProperty("referenceNumber").GetString());
        Assert.Equal("Rafidain", wRow.GetProperty("fa").GetProperty("bankName").GetString());
        Assert.Equal(120, wRow.GetProperty("dto").GetProperty("recordCount").GetInt32());

        // 3. Self-Join over HTTP (StaffNodes -> StaffNodes as mgr)
        const string selfJoinJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "StaffNodes",
              "alias": "mgr",
              "on": [{ "leftField": "ManagerId", "rightField": "Id" }]
            }
          ],
          "selects": ["Name", "mgr.Name"],
          "orders": [{ "sort": 1, "field": "Id", "direction": "Ascending" }]
        }
        """;

        (HttpStatusCode ss, JsonElement bs) = await PostRawAsync("/api/web-joins/staff/self-join", selfJoinJson);
        Assert.Equal(HttpStatusCode.OK, ss);
        List<JsonElement> staffRows = bs.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(JsonValueKind.Null, staffRows[0].GetProperty("mgr").ValueKind);
        Assert.Equal("Mustafa (CEO)", staffRows[1].GetProperty("mgr").GetProperty("name").GetString());
    }

    // =========================================================================
    // 3. Strongly-Typed Root FilterResult<T>, Summary & In-Memory Endpoints
    // =========================================================================

    [Fact]
    public async Task Post_typed_root_endpoint_filters_by_joined_table_and_rejects_joined_select_with_400()
    {
        const string validTypedJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "Uploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": ["Id", "ReferenceNumber", "NetAmount"],
          "conditionGroup": {
            "connector": "And",
            "conditions": [
              {
                "sort": 1,
                "field": "upload.IsVerified",
                "dataType": "Boolean",
                "operator": "Equal",
                "values": [true]
              }
            ]
          },
          "orders": [{ "sort": 1, "field": "NetAmount", "direction": "Descending" }]
        }
        """;

        (HttpStatusCode status, JsonElement body) = await PostRawAsync("/api/web-joins/payments/filter-typed", validTypedJson);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(2, body.GetProperty("totalCount").GetInt32());
        Assert.Equal("PAY-002", body.GetProperty("data")[0].GetProperty("referenceNumber").GetString());

        // Selecting a joined field on typed FilterResult<WebPayment> returns 400 BadRequest.
        const string invalidTypedJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "Uploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber", "upload.FileName"]
        }
        """;

        (HttpStatusCode badStatus, JsonElement badBody) = await PostRawAsync("/api/web-joins/payments/filter-typed", invalidTypedJson);
        Assert.Equal(HttpStatusCode.BadRequest, badStatus);
        Assert.Contains("upload.FileName", badBody.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Post_summary_and_in_memory_endpoints_handle_colliding_leaf_names_having_and_pagination_over_http()
    {
        // Both WebPayment and WebUpload have "Status" -> Summary preserves "Status" and "upload.Status" without collision!
        const string summaryJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "Uploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "groupBy": {
            "fields": ["Status", "upload.Status"],
            "aggregateBy": [
              { "alias": "PaymentsCount", "aggregator": "Count" },
              { "field": "NetAmount", "alias": "TotalNet", "aggregator": "Sumation" },
              { "field": "upload.TotalRecords", "alias": "MaxRecords", "aggregator": "Maximum" }
            ]
          },
          "having": {
            "connector": "And",
            "conditions": [
              {
                "sort": 1,
                "field": "PaymentsCount",
                "dataType": "Number",
                "operator": "GreaterThanOrEqual",
                "values": [1]
              }
            ]
          },
          "orders": [
            { "sort": 1, "field": "TotalNet", "direction": "Descending" }
          ],
          "page": { "pageNumber": 1, "pageSize": 10 }
        }
        """;

        // 1. EF Core SQLite HTTP endpoint
        (HttpStatusCode efStatus, JsonElement efBody) = await PostRawAsync("/api/web-joins/payments/summary", summaryJson);
        Assert.Equal(HttpStatusCode.OK, efStatus);
        Assert.Equal(3, efBody.GetProperty("totalCount").GetInt32());

        JsonElement topGroup = efBody.GetProperty("data")[0];
        Assert.Equal("Settled", topGroup.GetProperty("status").GetString());
        Assert.Equal("Approved", topGroup.GetProperty("uploadStatus").GetString());
        Assert.Equal(2, topGroup.GetProperty("paymentsCount").GetInt32());
        Assert.Equal(4000.0, topGroup.GetProperty("totalNet").GetDouble());
        Assert.Equal(120, topGroup.GetProperty("maxRecords").GetInt32());

        // Unmatched Left Join group (Draft / null) has maxRecords == null
        JsonElement draftGroup = efBody.GetProperty("data")[2];
        Assert.Equal("Draft", draftGroup.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, draftGroup.GetProperty("uploadStatus").ValueKind);
        Assert.Equal(JsonValueKind.Null, draftGroup.GetProperty("maxRecords").ValueKind);

        // 2. In-memory IEnumerable<T> HTTP endpoints (both Summary and FilterDynamic)
        (HttpStatusCode memSumStatus, JsonElement memSumBody) = await PostRawAsync("/api/web-joins/in-memory/summary", summaryJson);
        Assert.Equal(HttpStatusCode.OK, memSumStatus);
        Assert.Equal(3, memSumBody.GetProperty("totalCount").GetInt32());
        Assert.Equal(4000.0, memSumBody.GetProperty("data")[0].GetProperty("totalNet").GetDouble());

        const string memFilterJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "Uploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber", "upload.FileName"],
          "orders": [{ "sort": 1, "field": "upload.FileName", "direction": "Ascending" }]
        }
        """;

        (HttpStatusCode memFilterStatus, JsonElement memFilterBody) = await PostRawAsync("/api/web-joins/in-memory/filter-dynamic", memFilterJson);
        Assert.Equal(HttpStatusCode.OK, memFilterStatus);
        Assert.Equal(4, memFilterBody.GetProperty("totalCount").GetInt32());
    }

    // =========================================================================
    // 4. Guarded Multi-Tenant HTTP Endpoints, Masking, Aliasing & Audit Drain
    // =========================================================================

    [Fact]
    public async Task Guarded_endpoint_scopes_left_join_per_tenant_masks_and_aliases_expando_json_omits_DwNoSelect_and_drains_audit_middleware()
    {
        // selects: null so the sanitizer synthesizes projection (omitting InternalSecret) and renames FileName -> upload_file!
        const string guardedJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "GuardedUploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": null,
          "orders": [{ "sort": 1, "field": "Id", "direction": "Ascending" }]
        }
        """;

        // Call as Tenant 1: Upload 10 matches, Upload 20 (Tenant 2, linked by PAY-003) MUST come back as "upload": null!
        (HttpStatusCode t1Status, JsonElement t1Body) = await PostRawAsync(
            "/api/web-joins/guarded/filter-dynamic",
            guardedJson,
            new Dictionary<string, string> { ["X-Tenant-Id"] = "1" });

        Assert.Equal(HttpStatusCode.OK, t1Status);
        List<JsonElement> t1Rows = t1Body.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(4, t1Rows.Count);

        JsonElement pay1Upload = t1Rows[0].GetProperty("upload");
        Assert.Equal("tenant1_payroll.csv", pay1Upload.GetProperty("upload_file").GetString());
        Assert.False(pay1Upload.TryGetProperty("FileName", out _)); // Renamed to public alias!
        Assert.False(pay1Upload.TryGetProperty("InternalSecret", out _)); // Omitted by [DwNoSelect]!
        Assert.Equal("[REDACTED]", pay1Upload.GetProperty("SecretIban").GetString()); // Masked!

        // Cross-tenant row PAY-003 (UploadId = 20, Tenant 2) has upload == null for Tenant 1!
        Assert.Equal("PAY-003", t1Rows[2].GetProperty("referenceNumber").GetString());
        Assert.Equal(JsonValueKind.Null, t1Rows[2].GetProperty("upload").ValueKind);

        // Call as Tenant 2: Now PAY-003 sees Upload 20, while PAY-001 & PAY-002 see "upload": null!
        (HttpStatusCode t2Status, JsonElement t2Body) = await PostRawAsync(
            "/api/web-joins/guarded/filter-dynamic",
            guardedJson,
            new Dictionary<string, string> { ["X-Tenant-Id"] = "2" });

        Assert.Equal(HttpStatusCode.OK, t2Status);
        List<JsonElement> t2Rows = t2Body.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(JsonValueKind.Null, t2Rows[0].GetProperty("upload").ValueKind);
        Assert.Equal("tenant2_secret.csv", t2Rows[2].GetProperty("upload").GetProperty("upload_file").GetString());

        // Verify UseDwPolicyAudit() middleware drained DwAuditEvent for the joined entity!
        Assert.Contains(
            _auditSink.Events,
            ev => ev.EntityType == typeof(WebGuardedUpload).FullName && ev.FieldPath == "SecretIban");
    }

    [Fact]
    public async Task Guarded_summary_enforces_joined_MinGroupSize_strips_internal_floor_column_and_refuses_AmbiguousGroupKey()
    {
        // 1. Grouping Tenant 1 by upload.upload_file on Inner Join. The floor counts uploads, whose fee is what is summed, and not
        // the payments that repeat them, so a second upload of the same name is what makes two (>= MinGroupSize 2) -> 200 OK
        using (IServiceScope scope = _host.Services.CreateScope())
        {
            WebJoinDbContext db = scope.ServiceProvider.GetRequiredService<WebJoinDbContext>();
            db.GuardedUploads.Add(new WebGuardedUpload { Id = 12, TenantId = 1, FileName = "tenant1_payroll.csv", Fee = 24 });
            db.Payments.Add(new WebPayment { Id = 100, ReferenceNumber = "PAY-100", Status = "Settled", NetAmount = 10m, UploadId = 12 });
            await db.SaveChangesAsync();
        }

        const string passingSummary = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "GuardedUploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "groupBy": {
            "fields": ["upload.upload_file"],
            "aggregateBy": [
              { "field": "upload.Fee", "alias": "TotalFee", "aggregator": "Sumation" }
            ]
          }
        }
        """;

        (HttpStatusCode okStatus, JsonElement okBody) = await PostRawAsync(
            "/api/web-joins/guarded/summary",
            passingSummary,
            new Dictionary<string, string> { ["X-Tenant-Id"] = "1" });

        Assert.Equal(HttpStatusCode.OK, okStatus);
        JsonElement okRow = okBody.GetProperty("data")[0];
        Assert.Equal("tenant1_payroll.csv", okRow.GetProperty("uploadupload_file").GetString());
        Assert.False(okRow.TryGetProperty("__dwGroupSize", out _)); // Internal k-anonymity counter stripped!

        // 2. Same query for Tenant 2: Tenant 2 only has 1 payment (PAY-003) on Upload 20 (< MinGroupSize 2) -> group suppressed by k-anonymity floor!
        (HttpStatusCode smallStatus, JsonElement smallBody) = await PostRawAsync(
            "/api/web-joins/guarded/summary",
            passingSummary,
            new Dictionary<string, string> { ["X-Tenant-Id"] = "2" });

        Assert.Equal(HttpStatusCode.OK, smallStatus);
        Assert.Equal(0, smallBody.GetProperty("totalCount").GetInt32());
        Assert.Empty(smallBody.GetProperty("data").EnumerateArray());

        // 2b. Claiming the reserved __dwGroupSize alias is refused with 403 GroupTooSmall!
        const string reservedFloorAliasSummary = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "GuardedUploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "groupBy": {
            "fields": ["upload.upload_file"],
            "aggregateBy": [
              { "field": "upload.Fee", "alias": "__dwGroupSize", "aggregator": "Sumation" }
            ]
          }
        }
        """;

        (HttpStatusCode floorRefusedStatus, JsonElement floorRefusedBody) = await PostRawAsync(
            "/api/web-joins/guarded/summary",
            reservedFloorAliasSummary,
            new Dictionary<string, string> { ["X-Tenant-Id"] = "1" });
        Assert.Equal(HttpStatusCode.Forbidden, floorRefusedStatus);
        Assert.Equal("GroupTooSmall", floorRefusedBody.GetProperty("code").GetString());

        // 3. AmbiguousGroupKey when grouping by generalized upload.Fee where 21 and 24 round to the same bucket (20)!
        // First add a payment on Upload 11 so both Upload 10 (Fee=24) and Upload 11 (Fee=21) meet MinGroupSize=2 if we use MinGroupSize=1 or 2 rows.
        using (IServiceScope scope = _host.Services.CreateScope())
        {
            WebJoinDbContext db = scope.ServiceProvider.GetRequiredService<WebJoinDbContext>();
            db.Payments.AddRange(
                new WebPayment { Id = 101, ReferenceNumber = "PAY-101", Status = "Settled", NetAmount = 50m, UploadId = 11 },
                new WebPayment { Id = 102, ReferenceNumber = "PAY-102", Status = "Settled", NetAmount = 60m, UploadId = 11 });
            await db.SaveChangesAsync();
        }

        const string ambiguousSummary = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "GuardedUploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "groupBy": {
            "fields": ["upload.Fee"],
            "aggregateBy": [{ "alias": "Cnt", "aggregator": "Count" }]
          }
        }
        """;

        (HttpStatusCode ambStatus, JsonElement ambBody) = await PostRawAsync("/api/web-joins/guarded/summary", ambiguousSummary);
        Assert.Equal(HttpStatusCode.Forbidden, ambStatus);
        Assert.Equal("AmbiguousGroupKey", ambBody.GetProperty("code").GetString());
    }

    // =========================================================================
    // 5. HTTP Error Mapping, RequireWhere on Left Join, Strict Anti-Oracle & Config
    // =========================================================================

    [Fact]
    public async Task Guarded_and_unguarded_endpoints_enforce_PolicyRequired_DwNoJoin_Caps_Cost_RequireWhere_StrictAntiOracle_and_ConfigBinding()
    {
        // 1. Unguarded endpoint joining [DwEntity(RequirePolicy = true)] GuardedUploads -> 403 PolicyRequired
        const string bypassAttempt = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "GuardedUploads",
              "alias": "upload",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber"]
        }
        """;

        (HttpStatusCode s1, JsonElement b1) = await PostRawAsync("/api/web-joins/payments/filter-dynamic", bypassAttempt);
        Assert.Equal(HttpStatusCode.Forbidden, s1);
        Assert.Equal("PolicyRequired", b1.GetProperty("code").GetString());

        // 2. [DwNoJoin] on SecretUploadKey -> 403 FieldDeniedForJoin
        const string noJoinJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "GuardedUploads",
              "alias": "upload",
              "on": [{ "leftField": "SecretUploadKey", "rightField": "Id" }]
            }
          ]
        }
        """;

        (HttpStatusCode s2, JsonElement b2) = await PostRawAsync("/api/web-joins/guarded/filter-dynamic", noJoinJson);
        Assert.Equal(HttpStatusCode.Forbidden, s2);
        Assert.Equal("FieldDeniedForJoin", b2.GetProperty("code").GetString());

        // 3. MaxJoins = 1 via header -> 2 joins refused with 403 CapExceeded
        const string twoJoinsJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "GuardedUploads",
              "alias": "u1",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            },
            {
              "sort": 2,
              "type": "Left",
              "target": "FundingAccounts",
              "alias": "fa",
              "on": [{ "leftField": "ShortRegionCode", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber"]
        }
        """;

        (HttpStatusCode s3, JsonElement b3) = await PostRawAsync(
            "/api/web-joins/guarded/filter-dynamic",
            twoJoinsJson,
            new Dictionary<string, string> { ["X-Max-Joins"] = "1" });
        Assert.Equal(HttpStatusCode.Forbidden, s3);
        Assert.Equal("CapExceeded", b3.GetProperty("code").GetString());

        // 4. MaxQueryCost = 50 via header -> selecting [DwCost(60)] upload.HeavyBlob refused with 403 QueryCostExceeded
        const string heavyCostJson = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "GuardedUploads",
              "alias": "u1",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber", "u1.HeavyBlob"]
        }
        """;

        (HttpStatusCode s4, JsonElement b4) = await PostRawAsync(
            "/api/web-joins/guarded/filter-dynamic",
            heavyCostJson,
            new Dictionary<string, string> { ["X-Max-Cost"] = "50" });
        Assert.Equal(HttpStatusCode.Forbidden, s4);
        Assert.Equal("QueryCostExceeded", b4.GetProperty("code").GetString());

        // 5. [DwRequireWhere(Equal, In)] on Left Join: IsNull MUST NOT satisfy it -> 403 RequiredFilterMissing; Equal satisfies -> 200 OK
        const string requireWhereIsNull = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "RequireWhereLedgers",
              "alias": "ldg",
              "on": [{ "leftField": "ShortRegionCode", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber", "ldg.Title"],
          "conditionGroup": {
            "connector": "And",
            "conditions": [
              { "sort": 1, "field": "ldg.FiscalYear", "dataType": "Text", "operator": "IsNull", "values": [] }
            ]
          }
        }
        """;

        (HttpStatusCode s5, JsonElement b5) = await PostRawAsync("/api/web-joins/guarded/filter-dynamic", requireWhereIsNull);
        Assert.Equal(HttpStatusCode.Forbidden, s5);
        Assert.Equal("RequiredFilterMissing", b5.GetProperty("code").GetString());

        const string requireWhereEqual = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Left",
              "target": "RequireWhereLedgers",
              "alias": "ldg",
              "on": [{ "leftField": "ShortRegionCode", "rightField": "Id" }]
            }
          ],
          "selects": ["ReferenceNumber", "ldg.Title"],
          "conditionGroup": {
            "connector": "And",
            "conditions": [
              { "sort": 1, "field": "ldg.FiscalYear", "dataType": "Text", "operator": "Equal", "values": ["2026"] }
            ]
          }
        }
        """;

        (HttpStatusCode s6, JsonElement b6) = await PostRawAsync("/api/web-joins/guarded/filter-dynamic", requireWhereEqual);
        Assert.Equal(HttpStatusCode.OK, s6);
        Assert.Equal(2, b6.GetProperty("totalCount").GetInt32());

        // 6. Strict-tier anti-oracle parity over HTTP: unexposed target & non-existent field both redact field to "*" and leak no names!
        const string unexposedTargetStrict = """
        {
          "joins": [
            {
              "sort": 1,
              "type": "Inner",
              "target": "SecretInternalTable",
              "alias": "sec",
              "on": [{ "leftField": "UploadId", "rightField": "Id" }]
            }
          ]
        }
        """;

        (HttpStatusCode s7, JsonElement b7) = await PostRawAsync(
            "/api/web-joins/guarded/filter-dynamic",
            unexposedTargetStrict,
            new Dictionary<string, string> { ["X-Tier"] = "Strict" });
        Assert.Equal(HttpStatusCode.Forbidden, s7);
        Assert.Equal("JoinTargetDenied", b7.GetProperty("code").GetString());
        Assert.Equal("*", b7.GetProperty("field").GetString());
        Assert.DoesNotContain("SecretInternalTable", b7.GetProperty("error").GetString());

        // 7. DwPolicyOptions.Bind binds Caps:MaxJoins from IConfiguration
        IConfigurationRoot config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Policies:Caps:MaxJoins"] = "9",
                ["Policies:Caps:AllowManyToManyJoins"] = "true"
            })
            .Build();

        var boundOpts = new DwPolicyOptions();
        boundOpts.Bind(config.GetSection("Policies"));
        Assert.Equal(9, boundOpts.Caps.MaxJoins);
        Assert.True(boundOpts.Caps.AllowManyToManyJoins);
        Assert.False(new DwPolicyOptions().Caps.AllowManyToManyJoins);
    }
}
