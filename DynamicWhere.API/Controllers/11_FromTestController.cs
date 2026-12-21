using DynamicWhere.API.Data;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.API.Controllers;

/// <summary>
/// Demonstrates single-endpoint dynamic querying using <c>From</c> across unguarded and
/// policy-guarded <see cref="Filter"/>, <see cref="Summary"/>, and <see cref="Segment"/> requests.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class FromTestController : ControllerBase
{
    private readonly AppDbContext _context;

    public FromTestController(AppDbContext context)
    {
        _context = context;
    }

    private IReadOnlyDictionary<string, IQueryable> Sources() =>
        new Dictionary<string, IQueryable>(StringComparer.OrdinalIgnoreCase)
        {
            ["Customers"] = _context.Customers.AsNoTracking(),
            ["Orders"] = _context.Orders.AsNoTracking(),
            ["OrderItems"] = _context.OrderItems.AsNoTracking(),
            ["Products"] = _context.Products.AsNoTracking(),
            ["Categories"] = _context.Categories.AsNoTracking(),
            ["Reviews"] = _context.Reviews.AsNoTracking()
        };

    private IReadOnlyDictionary<string, IQueryable> PolicySources() =>
        new Dictionary<string, IQueryable>(StringComparer.OrdinalIgnoreCase)
        {
            ["Employee"] = _context.Employees.AsNoTracking(),
            ["Customers"] = _context.Customers.AsNoTracking(),
            ["Orders"] = _context.Orders.AsNoTracking()
        };

    /// <summary>Single endpoint to filter any allowed table by setting <c>filter.from</c>.</summary>
    [HttpPost("filter")]
    public async Task<IActionResult> Filter([FromBody] Filter filter, [FromQuery] bool getQueryString = false, CancellationToken ct = default)
    {
        try
        {
            var result = await Sources().ToListAsyncDynamic(filter, getQueryString, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Single endpoint to summarize any allowed table by setting <c>summary.from</c>.</summary>
    [HttpPost("summary")]
    public async Task<IActionResult> Summary([FromBody] Summary summary, [FromQuery] bool getQueryString = false, CancellationToken ct = default)
    {
        try
        {
            var result = await Sources().ToListAsync(summary, getQueryString, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Single endpoint to segment any allowed table by setting <c>segment.from</c>.</summary>
    [HttpPost("segment")]
    public async Task<IActionResult> Segment([FromBody] Segment segment, CancellationToken ct = default)
    {
        try
        {
            var result = await Sources().ToListAsync(segment, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Single policy-guarded endpoint driven by <c>filter.from</c>, enforcing each entity's rules and posture.</summary>
    [HttpPost("policy/filter")]
    public async Task<IActionResult> PolicyFilter(
        [FromBody] Filter filter,
        [FromQuery] string tenantId = "tenant-a",
        [FromQuery] string role = "viewer",
        [FromQuery] bool getQueryString = false,
        CancellationToken ct = default)
    {
        try
        {
            DwPolicyContext ctx = await DwPolicy.PrepareAsync(
                new DwPolicyContext()
                    .WithSubject(DwSubjectKind.Tenant, tenantId)
                    .WithSubject(DwSubjectKind.Role, role)
                    .WithValue("TenantId", tenantId),
                ct);

            var handle = PolicySources().ApplyPolicy(ctx);
            var result = await handle.ToListAsyncDynamic(filter, getQueryString, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
