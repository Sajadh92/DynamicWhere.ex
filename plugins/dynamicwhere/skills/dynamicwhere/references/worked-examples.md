<!-- Generated from llms.txt section 35 by build/skill/generate.mjs. Do not edit. -->

## 35. Worked examples (C#)

### Usings

```csharp
using DynamicWhere.ex.Source;            // extension methods
using DynamicWhere.ex.Classes.Core;      // JoinBy JoinCondition Condition ConditionGroup GroupBy AggregateBy OrderBy PageBy ConditionSet
using DynamicWhere.ex.Classes.Complex;   // Filter Summary Segment
using DynamicWhere.ex.Classes.Result;    // FilterResult<T> SummaryResult SegmentResult<T>
using DynamicWhere.ex.Enums;             // JoinType DataType Operator Connector Aggregator Direction Intersection
using DynamicWhere.ex.Exceptions;        // LogicException PolicyException
```

### Join, as a chain (3.7.0)

```csharp
// Build the sources once and pass the same dictionary to every Join of the chain.
var joinSources = new Dictionary<string, IQueryable> { ["Categories"] = db.Categories.AsNoTracking() };

var category = new JoinBy
{
    Sort = 1, Type = JoinType.Left, Target = "Categories", Alias = "cat",
    On = { new JoinCondition { LeftField = "CategoryId", RightField = "Id" } },
};

JoinedQuery<Product> joined = db.Products.AsNoTracking()
    .Join(category, joinSources)
    .Where(new Condition { Sort = 1, Field = "cat.Name", DataType = DataType.Text,
                           Operator = Operator.IContains, Values = { "phone" } })
    .Order(new OrderBy { Sort = 1, Field = "Name" });

FilterResult<dynamic> rows = await joined.ToListAsyncDynamic(new Filter          // { Id, Name, cat: { Name } }
{
    Selects = new List<string> { "Id", "Name", "cat.Name" },
    Page = new PageBy { PageNumber = 1, PageSize = 25 },
});

SummaryResult perCategory = await joined.ToListAsync(new Summary                 // { catName, Products }
{
    GroupBy = new GroupBy
    {
        Fields = { "cat.Name" },
        AggregateBy = { new AggregateBy { Alias = "Products", Aggregator = Aggregator.Count } },
    },
});
```

### Filter

```csharp
var filter = new Filter
{
    ConditionGroup = new ConditionGroup
    {
        Connector = Connector.And,
        Conditions =
        {
            new Condition { Sort = 1, Field = "Department", DataType = DataType.Text,
                            Operator = Operator.Equal, Values = { "Engineering" } },
            new Condition { Sort = 2, Field = "Salary", DataType = DataType.Number,
                            Operator = Operator.Between, Values = { 50000, 120000 } },
        },
    },
    Orders = new List<OrderBy> { new() { Sort = 1, Field = "HireDate", Direction = Direction.Descending } },
    Page = new PageBy { PageNumber = 1, PageSize = 25 },
    Selects = new List<string> { "Id", "FirstName", "Department" },
};

FilterResult<Employee> page = await db.Employees.ToListAsync(filter);            // whole Employee rows, unselected members default
FilterResult<dynamic>  slim = await db.Employees.ToListAsyncDynamic(filter);     // rows with Id, FirstName, Department only
```

### Summary

```csharp
var summary = new Summary
{
    GroupBy = new GroupBy
    {
        Fields = { "Department" },
        AggregateBy =
        {
            new AggregateBy { Field = "Salary", Alias = "Total", Aggregator = Aggregator.Sumation },
            new AggregateBy { Alias = "Headcount", Aggregator = Aggregator.Count },
        },
    },
    Having = new ConditionGroup
    {
        Conditions = { new Condition { Sort = 1, Field = "Headcount", DataType = DataType.Number,
                                       Operator = Operator.GreaterThanOrEqual, Values = { 3 } } },
    },
    Orders = new List<OrderBy> { new() { Sort = 1, Field = "Total", Direction = Direction.Descending } },
};

SummaryResult result = await db.Employees.ToListAsync(summary);
foreach (dynamic row in result.Data) Console.WriteLine($"{row.Department}: {row.Total} ({row.Headcount})");
```

### Segment

```csharp
var active  = new ConditionGroup { Conditions = { new Condition { Sort = 1, Field = "IsActive", DataType = DataType.Boolean,
                                                                   Operator = Operator.Equal, Values = { true } } } };
var onLeave = new ConditionGroup { Conditions = { new Condition { Sort = 1, Field = "Status", DataType = DataType.Enum,
                                                                   Operator = Operator.Equal, Values = { "OnLeave" } } } };

var segment = new Segment
{
    ConditionSets =
    {
        new ConditionSet { Sort = 1, ConditionGroup = active },
        new ConditionSet { Sort = 2, Intersection = Intersection.Except, ConditionGroup = onLeave },
    },
};

SegmentResult<Employee> result = await db.Employees.AsNoTracking().ToListAsync(segment);   // one query
```

### An ASP.NET Core endpoint

```csharp
builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));          // accept "IContains", not only 5

app.MapPost("/employees/search", async (Filter filter, AppDbContext db) =>
{
    try
    {
        return Results.Ok(await db.Employees.ToListAsync(filter));
    }
    catch (LogicException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
    catch (System.Linq.Dynamic.Core.Exceptions.ParseException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});
```

### A policy-protected entity

The examples above query `Employee` unguarded. Declared as below, with `RequirePolicy = true`, each of those calls
throws `PolicyRequired`: query it through `ApplyPolicy`, as the next example does.

```csharp
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Enums;

[DwEntity(RequirePolicy = true)]
public class Employee
{
    public Guid Id { get; set; }

    public string FirstName { get; set; } = string.Empty;

    // Confirmable, not searchable, and unreadable: the operators stop a sweep,
    // the token stops the read, and [DwNoOrder] stops the sort from ranking it.
    [DwAlias("Code")]
    [DwOperators(Allow = new[] { Operator.Equal, Operator.In })]
    [DwMask(MaskStrategy.Tokenize)]
    [DwNoOrder]
    public string EmployeeCode { get; set; } = string.Empty;

    [DwMask(MaskStrategy.Email)]
    [DwNoOrder]
    public string Email { get; set; } = string.Empty;

    // Rounded on the way out, aggregatable only over groups of five or more.
    [DwGeneralize(GeneralizeMode.Round, Step = 5000, AllowAggregate = true, MinGroupSize = 5)]
    [DwNoOrder, DwAudit, DwCost(10)]
    public decimal Salary { get; set; }

    // Every guarded query is scoped to this, asked for or not.
    [DwForceWhere(Operator.Equal, Value = "true")]
    public bool IsActive { get; set; }

    // The caller's tenant, from the context.
    [DwForceWhere(Operator.Equal, ContextValue = "TenantId")]
    [DwNoWhere, DwNoSelect]
    public int TenantId { get; set; }

    [DwDenied]
    public JsonDocument? WorkSchedule { get; set; }
}
```

### Wiring the policy layer

```csharp
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Policies.Tokens;

// Program.cs — once
builder.Services.AddDwPolicies(builder.Configuration.GetSection("DynamicWhere:Policies"), options =>
{
    options.Entities.Expose<Employee>("Employee");
    options.TokenVault = new InMemoryTokenVault();       // RedisTokenVault or EfTokenVault in production
});
DwPolicy.ValidateModel(DwPolicy.Options, typeof(Employee));   // throws InvalidOperationException on any model error

// per request
app.MapPost("/employees/search", async (Filter filter, HttpContext http, AppDbContext db) =>
{
    DwPolicyContext caller = await DwPolicy.PrepareAsync(new DwPolicyContext()
        .WithSubject(DwSubjectKind.User, http.User.FindFirstValue(ClaimTypes.NameIdentifier)!)
        .WithSubject(DwSubjectKind.Role, "Support")
        .WithValue("TenantId", int.Parse(http.User.FindFirstValue("tenant_id")!)));
    // with the ASP.NET Core package: DwPolicyContext caller = await http.GetPolicyContextAsync(claimsOptions);

    try
    {
        FilterResult<Employee> result = await db.Employees.ApplyPolicy(caller).ToListAsync(filter);
        return Results.Ok(result);                       // result.Policy: the trace; null under Strict by default
    }
    catch (PolicyException ex) { return Results.Json(new { error = ex.Code, field = ex.FieldPath }, statusCode: 403); }
    catch (LogicException ex)  { return Results.BadRequest(new { error = ex.Message }); }
});
```

### An export under a purpose (3.4.0)

```csharp
// Program.cs — the screens' caps come from configuration; the export declares a purpose of its own
builder.Services.AddDwPolicies(builder.Configuration.GetSection("DynamicWhere:Policies"), options =>
{
    options.Entities.Expose<Tenant>("Tenant");
    options.Caps.Purposes["excel"] = new DwPageCaps { MaxPageSize = 10_000, DefaultPageSize = 10_000 };
});

// the export endpoint: the host names the purpose, never the request
app.MapPost("/tenants/export", async (Filter filter, HttpContext http, AppDbContext db, CancellationToken ct) =>
{
    DwPolicyContext caller = await DwPolicy.PrepareAsync(new DwPolicyContext { Purpose = "excel" }
        .WithSubject(DwSubjectKind.User, http.User.FindFirstValue(ClaimTypes.NameIdentifier)!));

    FilterResult<Tenant> file = await db.Tenants.ApplyPolicy(caller).ToListAsync(filter, ct);   // one statement
    bool truncated = file.TotalCount > file.Data.Count;                                          // cut at 10,000

    return Results.Ok(new { file.Data, file.TotalCount, truncated });
});
```

### One endpoint for several tables, with From (3.8.0)

```csharp
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Source;

// Program.cs — once. The catalogue is the allow-list of From, and Strict answers every refused name alike.
builder.Services.AddDwPolicies(builder.Configuration.GetSection("DynamicWhere:Policies"), options =>
{
    options.Tier = DwTier.Strict;
    options.RequireFrom = true;              // a request says which table it reads
    options.RequireCatalogForFrom = true;    // and only an exposed one answers, as root or as join target
    options.Entities.Expose<Product>("Products").Expose<Category>("Categories");
});

// per request
app.MapPost("/query", async (Filter filter, HttpContext http, AppDbContext db, CancellationToken ct) =>
{
    // Built here, from this request's DbContext. One dictionary for the application would share a context.
    Dictionary<string, IQueryable> sources = new()
    {
        ["Products"]   = db.Products,
        ["Categories"] = db.Categories,
    };

    DwPolicyContext caller = await DwPolicy.PrepareAsync(new DwPolicyContext()
        .WithSubject(DwSubjectKind.User, http.User.FindFirstValue(ClaimTypes.NameIdentifier)!)
        .WithValue("TenantId", int.Parse(http.User.FindFirstValue("tenant_id")!)), ct);

    try
    {
        FilterResult<dynamic> result = await sources.ApplyPolicy(caller).ToListAsyncDynamic(filter, ct);
        return Results.Ok(result);
    }
    catch (PolicyException ex) { return Results.Json(new { error = ex.Code, field = ex.FieldPath }, statusCode: 403); }
    catch (LogicException ex)  { return Results.BadRequest(new { error = ex.Message }); }
}).RequireAuthorization();
```

```jsonc
// POST /query — enum names need JsonStringEnumConverter (section 9); send 1 for "Left" without it
{ "from": "Products",
  "joins": [ { "sort": 1, "type": "Left", "target": "Categories", "alias": "cat",
               "on": [ { "leftField": "CategoryId", "rightField": "Id" } ] } ],
  "selects": ["Id", "Name", "cat.Name"],
  "page": { "pageNumber": 1, "pageSize": 25 } }
```

```csharp
// The host chooses the row type and the request the rest: a guarded, typed chain from a name.
PolicyQueryable<Product> products = sources.ApplyPolicy(caller).From<Product>("Products");
FilterResult<Product> page = await products.ToListAsync(filter, ct);

// Without a policy, for an internal tool. The dictionary is then the only allow-list.
FilterResult<dynamic> rows = await sources.ToListAsyncDynamic(filter, ct);
IQueryable<Product> plain = sources.From<Product>("Products");
```
