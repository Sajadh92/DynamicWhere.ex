<!-- Generated from llms.txt section 10 by build/skill/generate.mjs. Do not edit. -->

## 10. JSON recipes

Field names follow this model:

```
Product     Id:Guid  Name:string  Price:decimal  Rating:double  StockQuantity:int  IsActive:bool
            CreatedAt:DateTime  UpdatedAt:DateTime?  Tags:List<string>  CategoryId:Guid?
            Category:Category?  OrderItems:ICollection<OrderItem>  Reviews:ICollection<Review>
Category    Id:Guid  Name:string  ParentCategory:Category?
OrderItem   Id:Guid  Quantity:int  ProductId:Guid  Product:Product
Review      Id:Guid  Rating:int
Order       Id:Guid  Status:OrderStatus  TotalAmount:decimal  CustomerId:Guid  OrderItems:ICollection<OrderItem>
Customer    Id:Guid  Orders:ICollection<Order>
OrderStatus Pending Confirmed Processing Shipped Delivered Cancelled Refunded
```

### Projection — Select, SelectDynamic

```json
["Id", "Name", "Category.Name", "OrderItems.Quantity"]
```

```
Select<Product>          Product { Id, Name, Category { Id, Name }, OrderItems [ { Id, Quantity } ] }, every other member default
SelectDynamic<Product>   { Id, Name, Category: { Name }, OrderItems: [ { Quantity } ] }
```

A bare path list is the body of `Select` / `SelectDynamic`; inside a Filter or Segment the same list goes in `selects`.

### Join — a source with no navigation

```json
{
  "joins": [
    { "sort": 1, "type": "Left", "target": "Categories", "alias": "cat",
      "on": [{ "leftField": "CategoryId", "rightField": "Id" }] }
  ],
  "conditionGroup": {
    "conditions": [{ "sort": 1, "field": "IsActive", "dataType": "Boolean", "operator": "Equal", "values": [true] }]
  },
  "selects": ["Name", "cat.Name"],
  "orders": [{ "sort": 1, "field": "cat.Name" }],
  "page": { "pageNumber": 1, "pageSize": 25 }
}
```

`target` is a key of the host's `joinSources`, and every other clause names the joined fields by `alias`. Run it through
an overload taking `joinSources`: `ToListAsyncDynamic(filter, joinSources)` returns `{ Name, cat: { Name } }`, with `cat`
null where a `Left` join found no match. `joins` goes in a Filter or a Summary, never in a Segment (section 6).

### Where — one Condition per DataType

```jsonc
{ "sort": 1, "field": "Name",       "dataType": "Text",     "operator": "IContains",          "values": ["pro"] }
{ "sort": 1, "field": "Price",      "dataType": "Number",   "operator": "Between",            "values": [10, 500.5] }
{ "sort": 1, "field": "IsActive",   "dataType": "Boolean",  "operator": "Equal",              "values": [true] }
{ "sort": 1, "field": "CreatedAt",  "dataType": "Date",     "operator": "GreaterThanOrEqual", "values": ["2024-01-01"] }
{ "sort": 1, "field": "CreatedAt",  "dataType": "DateTime", "operator": "LessThan",           "values": ["2024-06-15T14:30:00"] }
{ "sort": 1, "field": "UpdatedAt",  "dataType": "DateTime", "operator": "IsNull",             "values": [] }
{ "sort": 1, "field": "CategoryId", "dataType": "Guid",     "operator": "In",                 "values": ["a1b2c3d4-e5f6-7890-abcd-ef1234567890"] }
{ "sort": 1, "field": "Status",     "dataType": "Enum",     "operator": "In",                 "values": ["Pending", "Shipped"] }   // on Order
```

Each line is a separate `Condition` body. The Between line becomes `(Price != null && Price >= 10 && Price <= 500.5)`.

### Where — nested AND / OR

```json
{
  "connector": "And",
  "conditions": [
    { "sort": 1, "field": "IsActive", "dataType": "Boolean", "operator": "Equal", "values": [true] }
  ],
  "subConditionGroups": [
    {
      "sort": 1,
      "connector": "Or",
      "conditions": [
        { "sort": 1, "field": "Price",  "dataType": "Number", "operator": "LessThan",           "values": [20] },
        { "sort": 2, "field": "Rating", "dataType": "Number", "operator": "GreaterThanOrEqual", "values": [4.5] }
      ]
    }
  ]
}
```

`IsActive AND (Price < 20 OR Rating >= 4.5)`.

### Where — a path through collections (on Customer)

```json
{ "sort": 1, "field": "Orders.OrderItems.Product.Name", "dataType": "Text", "operator": "IContains", "values": ["laptop"] }
```

`(Orders.Any(i1 => i1.OrderItems.Any(i2 => i2.Product.Name != null && i2.Product.Name.ToLower().Contains("laptop"))))`
— a customer matches when some order has some item whose product name contains "laptop".

### Order — several keys, across collections

```json
[
  { "sort": 1, "field": "Category.Name",           "direction": "Ascending" },
  { "sort": 2, "field": "Reviews.Rating",          "direction": "Descending" },
  { "sort": 3, "field": "OrderItems.Product.Name" }
]
```

`Category.Name asc, Reviews.Select(Rating).DefaultIfEmpty().Max() desc, OrderItems.Min(Product.Name) asc`.

### Page

```json
{ "pageNumber": 3, "pageSize": 25 }
```

Skip 50, take 25.

### Filter — typed and dynamic

```json
{
  "conditionGroup": {
    "connector": "And",
    "conditions": [
      { "sort": 1, "field": "Price",         "dataType": "Number", "operator": "GreaterThan", "values": [50] },
      { "sort": 2, "field": "Category.Name", "dataType": "Text",   "operator": "IEqual",      "values": ["smartphones"] }
    ]
  },
  "selects": ["Id", "Name", "Price", "Category.Name"],
  "orders": [{ "sort": 1, "field": "Price", "direction": "Descending" }],
  "page": { "pageNumber": 1, "pageSize": 10 }
}
```

```
ToListAsync          FilterResult<Product>: data[i] = Product { Id, Name, Price, Category { Id, Name } }, everything else default
ToListAsyncDynamic   FilterResult<dynamic>: data[i] = { Id, Name, Price, Category: { Name } }
```

### Summary — group, aggregate, having, order by alias

```json
{
  "conditionGroup": {
    "connector": "And",
    "conditions": [{ "sort": 1, "field": "IsActive", "dataType": "Boolean", "operator": "Equal", "values": [true] }]
  },
  "groupBy": {
    "fields": ["Category.Name"],
    "aggregateBy": [
      { "alias": "ProductCount", "aggregator": "Count" },
      { "field": "Price", "alias": "AvgPrice", "aggregator": "Average" },
      { "field": "Price", "alias": "Revenue",  "aggregator": "Sumation" }
    ]
  },
  "having": {
    "connector": "And",
    "conditions": [{ "sort": 1, "field": "ProductCount", "dataType": "Number", "operator": "GreaterThan", "values": [5] }]
  },
  "orders": [{ "sort": 1, "field": "Revenue", "direction": "Descending" }],
  "page": { "pageNumber": 1, "pageSize": 10 }
}
```

`SummaryResult`: `data[i] = { CategoryName, ProductCount, AvgPrice, Revenue }`; `totalCount` = groups left after
having. `Group<T>` takes the same `groupBy` object and returns the rows without having, order or page.

### Segment — Union, Intersect, Except

```json
{
  "conditionSets": [
    { "sort": 1, "conditionGroup": { "conditions": [
      { "sort": 1, "field": "IsActive", "dataType": "Boolean", "operator": "Equal", "values": [true] }] } },
    { "sort": 2, "intersection": "Union", "conditionGroup": { "conditions": [
      { "sort": 1, "field": "Price", "dataType": "Number", "operator": "GreaterThan", "values": [100] }] } },
    { "sort": 3, "intersection": "Except", "conditionGroup": { "conditions": [
      { "sort": 1, "field": "StockQuantity", "dataType": "Number", "operator": "Equal", "values": [0] }] } }
  ],
  "orders": [{ "sort": 1, "field": "Price", "direction": "Descending" }],
  "page": { "pageNumber": 1, "pageSize": 20 }
}
```

`SegmentResult<Product>`: (active UNION price > 100) EXCEPT out-of-stock, combined into one query and ordered and
paged in the database. `selects` can be added; it projects the page, as for a filter (section 6).

---

