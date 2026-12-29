// The four requests on the home page, each with the SQL it becomes.
//
// Nothing here is written from memory. Each JSON body was bound to its shape and passed to the C# beside
// it, with the NuGet package (CAPTURED_WITH) on EF Core 8 and a real SQL Server 2022, over a context with
// Products, Categories, Orders and Customers. The SQL is the command sent for the rows, with long lines
// broken. Every request also sends a COUNT(*), which is not shown.
//
// Only the Join tab may have a JOIN in its SQL. A path such as `Category.Name` is valid and makes EF Core
// add one, but beside a request that names no join it reads as a mistake.
//
// A request with `selects` uses the dynamic call: the typed one returns a whole Product, with every field
// that was not selected at its default, so each product would read `isActive: false`.
// Change a JSON body or a call and run it again.

/** The library version the SQL below came from. It moves only when the SQL is captured again. */
export const CAPTURED_WITH = "3.9.0";

export type HomeExample = { id: string; tab: string; asks: string; json: string; csharp: string; sql: string; href: string };

export const HOME_EXAMPLES: HomeExample[] = [
  {
    id: "filter",
    tab: "Filter",
    asks: "Active products over 50, most expensive first, ten to a page.",
    href: "/docs/classes/filter",
    json: `{
  "conditionGroup": {
    "connector": "And",
    "conditions": [
      { "sort": 1, "field": "Price", "dataType": "Number",
        "operator": "GreaterThan", "values": [50] },
      { "sort": 2, "field": "IsActive", "dataType": "Boolean",
        "operator": "Equal", "values": [true] }
    ]
  },
  "selects": ["Id", "Name", "Price"],
  "orders": [
    { "sort": 1, "field": "Price", "direction": "Descending" }
  ],
  "page": { "pageNumber": 1, "pageSize": 10 }
}`,
    csharp: `FilterResult<dynamic> result =
    await db.Products.ToListAsyncDynamic(filter);`,
    sql: `SELECT [p].[Id], [p].[Name], [p].[Price]
FROM [Products] AS [p]
WHERE [p].[Price] > 50.0 AND [p].[IsActive] = CAST(1 AS bit)
ORDER BY [p].[Price] DESC
OFFSET @__p_0 ROWS FETCH NEXT @__p_1 ROWS ONLY`,
  },
  {
    id: "join",
    tab: "Join",
    asks: "Orders with their customer, for customers in Baghdad.",
    href: "/docs/examples/joins",
    json: `{
  "joins": [
    { "sort": 1, "type": "Inner", "target": "Customers",
      "alias": "c",
      "on": [{ "leftField": "CustomerId", "rightField": "Id" }] }
  ],
  "conditionGroup": {
    "connector": "And",
    "conditions": [
      { "sort": 1, "field": "c.City", "dataType": "Text",
        "operator": "Equal", "values": ["Baghdad"] }
    ]
  },
  "selects": ["Id", "Total", "c.Name"],
  "orders": [
    { "sort": 1, "field": "Total", "direction": "Descending" }
  ],
  "page": { "pageNumber": 1, "pageSize": 10 }
}`,
    csharp: `var sources = new Dictionary<string, IQueryable>
{
    ["Customers"] = db.Customers
};
var result = await db.Orders.ToListAsyncDynamic(filter, sources);`,
    sql: `SELECT TOP(@__p_0) [o].[Id], [o].[Total], [c].[Name]
FROM [Orders] AS [o]
INNER JOIN [Customers] AS [c] ON [o].[CustomerId] = [c].[Id]
WHERE [c].[City] = N'Baghdad'
ORDER BY [o].[Total] DESC`,
  },
  {
    id: "summary",
    tab: "Group",
    asks: "Average price in every category that has more than five products.",
    href: "/docs/classes/summary",
    json: `{
  "groupBy": {
    "fields": ["CategoryId"],
    "aggregateBy": [
      { "alias": "Products", "aggregator": "Count" },
      { "alias": "AvgPrice", "field": "Price",
        "aggregator": "Average" }
    ]
  },
  "having": {
    "connector": "And",
    "conditions": [
      { "sort": 1, "field": "Products", "dataType": "Number",
        "operator": "GreaterThan", "values": [5] }
    ]
  },
  "orders": [
    { "sort": 1, "field": "AvgPrice", "direction": "Descending" }
  ]
}`,
    csharp: `SummaryResult result =
    await db.Products.ToListAsync(summary);`,
    sql: `SELECT [p].[CategoryId], COUNT(*) AS [Products],
    AVG([p].[Price]) AS [AvgPrice]
FROM [Products] AS [p]
GROUP BY [p].[CategoryId]
HAVING COUNT(*) > 5
ORDER BY AVG([p].[Price]) DESC`,
  },
  {
    id: "segment",
    tab: "Set operation",
    asks: "Products over 50, except the inactive ones.",
    href: "/docs/classes/segment",
    json: `{
  "conditionSets": [
    { "sort": 1,
      "conditionGroup": { "connector": "And", "conditions": [
        { "sort": 1, "field": "Price", "dataType": "Number",
          "operator": "GreaterThan", "values": [50] } ] } },
    { "sort": 2, "intersection": "Except",
      "conditionGroup": { "connector": "And", "conditions": [
        { "sort": 1, "field": "IsActive", "dataType": "Boolean",
          "operator": "Equal", "values": [false] } ] } }
  ],
  "orders": [
    { "sort": 1, "field": "Name", "direction": "Ascending" }
  ],
  "page": { "pageNumber": 1, "pageSize": 20 }
}`,
    csharp: `SegmentResult<Product> result =
    await db.Products.ToListAsync(segment);`,
    sql: `SELECT [p].[Id], [p].[CategoryId], [p].[IsActive], [p].[Name],
    [p].[Price]
FROM [Products] AS [p]
WHERE [p].[Price] > 50.0 AND NOT EXISTS (
    SELECT 1
    FROM [Products] AS [p0]
    WHERE [p0].[IsActive] = CAST(0 AS bit)
        AND [p0].[Id] = [p].[Id])
ORDER BY [p].[Name]
OFFSET @__p_0 ROWS FETCH NEXT @__p_1 ROWS ONLY`,
  },
];
