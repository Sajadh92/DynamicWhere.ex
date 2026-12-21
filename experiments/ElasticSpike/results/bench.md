# DynamicWhere.ex over LINQ to ES|QL — benchmark

Generated 2026-12-21 01:11 UTC. Elasticsearch 9.6.0, single node in a Docker container (colima VM, 4 vCPU, 6 GiB; Elasticsearch heap 512 MB) on a laptop: Apple M5 Pro, 18 logical CPUs, 24 GB RAM, Darwin 27.2.0 Darwin Kernel Version 27.2.0: Wed Oct 14 23:47:58 PDT 2026; root:xnu-13432.41.4~25/RELEASE_ARM64_T6050, .NET 8.0.30. Elastic.Clients.Elasticsearch 9.5.4. Index `bench-products`: 200,000 Product documents, one shard, no replicas, the matrix's mapping, fixed seed. **Only the relative numbers mean anything.**

Method: per scenario and path, one verification run, 20 warmup and 200 measured iterations, sequential, wall clock by Stopwatch around the whole client call (request, response, parsing). `took` is the server's own time, whole milliseconds (the provider in path (a) does not expose it). DSL requests run with `request_cache=false`.

- **(a)** the library builds the query from a request object (`Filter` or `Group`), executed by LINQ to ES|QL; the spike appends `Take(20)` because the library's `Page` emits `Skip`, which the provider refuses. Rows become `Product` objects.
- **(b)** the ES|QL text (a) renders, sent as a string through `client.Esql.QueryAsync`; only the key columns are read from the JSON.
- **(c)** hand-written Query DSL through `client.SearchAsync<Product>`: bool/filter with term, range, wildcard or match, sort, size 20.

| Scenario | Path | Median ms | p95 ms | Median took ms | Rows | Note |
|---|---|---:|---:|---:|---:|---|
| Keyword equality (category = Home) | (a) DynamicWhere over LINQ to ES\|QL | 2.95 | 3.90 | – | 20 | (b) same rows as (a); (c) same rows as (a) |
|  | (b) raw ES\|QL string | 2.52 | 3.23 | 1.00 | 20 |  |
|  | (c) native Query DSL | 1.13 | 1.39 | 0.00 | 20 |  |
| Numeric range (price 100..200) | (a) DynamicWhere over LINQ to ES\|QL | 2.48 | 3.14 | – | 20 | (b) same rows as (a); (c) same rows as (a) |
|  | (b) raw ES\|QL string | 2.03 | 2.32 | 1.00 | 20 |  |
|  | (c) native Query DSL | 0.97 | 1.16 | 0.00 | 20 |  |
| Equality AND range AND bool | (a) DynamicWhere over LINQ to ES\|QL | 2.53 | 3.38 | – | 20 | (b) same rows as (a); (c) same rows as (a) |
|  | (b) raw ES\|QL string | 2.08 | 2.44 | 1.00 | 20 |  |
|  | (c) native Query DSL | 0.94 | 1.16 | 0.00 | 20 |  |
| Contains on keyword (name *Lamp*) | (a) DynamicWhere over LINQ to ES\|QL | 3.16 | 3.74 | – | 20 | (b) same rows as (a); (c) same rows as (a) |
|  | (b) raw ES\|QL string | 3.42 | 4.77 | 2.00 | 20 |  |
|  | (c) native Query DSL | 2.08 | 3.29 | 1.00 | 20 |  |
| Same word on text field (description: LIKE vs match) | (a) DynamicWhere over LINQ to ES\|QL | 49.77 | 62.64 | – | 20 | (b) same rows as (a); (c) different rows, as expected: 2 of 20 ids shared with (a); total rows: ES\|QL LIKE "*wireless*" 46,898, DSL match "wireless" 46,898; (a)/(b) take the first 20 by id, (c) the first 20 by score, so the pages differ even where the totals agree |
|  | (b) raw ES\|QL string | 52.87 | 63.41 | 51.00 | 20 |  |
|  | (c) native Query DSL | 2.13 | 3.90 | 0.00 | 20 |  |
| Case-insensitive contains (name ~ lamp) | (a) DynamicWhere over LINQ to ES\|QL | 5.02 | 6.90 | – | 20 | (b) same rows as (a); (c) same rows as (a) |
|  | (b) raw ES\|QL string | 5.32 | 7.07 | 3.00 | 20 |  |
|  | (c) native Query DSL | 3.44 | 4.63 | 1.00 | 20 |  |
| Sort by price desc top 20, projected (id, name, price) | (a) DynamicWhere over LINQ to ES\|QL | 4.13 | 5.71 | – | 20 | (b) same rows as (a); (c) same rows as (a) |
|  | (b) raw ES\|QL string | 3.46 | 5.11 | 2.00 | 20 |  |
|  | (c) native Query DSL | 2.15 | 3.48 | 1.00 | 20 |  |
| Group by category: count, avg price | (a) DynamicWhere over LINQ to ES\|QL | 7.91 | 10.65 | – | 5 | (b) same rows as (a); (c) same rows as (a) |
|  | (b) raw ES\|QL string | 9.78 | 12.97 | 7.00 | 5 |  |
|  | (c) native Query DSL | 4.73 | 9.92 | 2.00 | 5 |  |
| Deep page: rows 10,001-10,020 by price (keyset / search_after) | (a) DynamicWhere over LINQ to ES\|QL | 10.29 | 17.55 | – | 20 | (b) same rows as (a); (c) same rows as (a); (a) equals rows 10,001-10,020 of the generated data sorted in memory; cursor (price 50.93, id 187222) read once with a size-10,000 DSL search; not timed; DSL from=10000, size=20 refused: Result window is too large, from + size must be less than or equal to: [10000] but was [10020]. See the scroll api for a more efficient way to request large data sets. This limit can be set by changin…; ES\|QL has no OFFSET; `LIMIT 10020` (to drop 10,000 rows client-side) returned 10,000 rows |
|  | (b) raw ES\|QL string | 6.84 | 16.23 | 4.00 | 20 |  |
|  | (c) native Query DSL | 2.71 | 3.92 | 1.00 | 20 |  |

## Ratio (a) / (c) and the client-side cost of (a)

Build = the library composes the IQueryable from the request and `ToEsqlString()` renders it, no server; 100 warmup, 1,000 measured.

| Scenario | (a) median ms | (b) median ms | (c) median ms | (a)/(c) | Build mean µs | Build p95 µs |
|---|---:|---:|---:|---:|---:|---:|
| Keyword equality (category = Home) | 2.95 | 2.52 | 1.13 | 2.6× | 97 | 113 |
| Numeric range (price 100..200) | 2.48 | 2.03 | 0.97 | 2.6× | 115 | 118 |
| Equality AND range AND bool | 2.53 | 2.08 | 0.94 | 2.7× | 55 | 54 |
| Contains on keyword (name *Lamp*) | 3.16 | 3.42 | 2.08 | 1.5× | 27 | 26 |
| Same word on text field (description: LIKE vs match) | 49.77 | 52.87 | 2.13 | 23.4× | 33 | 50 |
| Case-insensitive contains (name ~ lamp) | 5.02 | 5.32 | 3.44 | 1.5× | 36 | 46 |
| Sort by price desc top 20, projected (id, name, price) | 4.13 | 3.46 | 2.15 | 1.9× | 17 | 20 |
| Group by category: count, avg price | 7.91 | 9.78 | 4.73 | 1.7× | 36 | 36 |
| Deep page: rows 10,001-10,020 by price (keyset / search_after) | 10.29 | 6.84 | 2.71 | 3.8× | 84 | 139 |

## ES|QL each scenario sent

- Keyword equality (category = Home): `FROM bench-products | WHERE (category IS NOT NULL AND category == "Home") | SORT id | LIMIT 20`
- Numeric range (price 100..200): `FROM bench-products | WHERE ((price IS NOT NULL AND price >= 100) AND price <= 200) | SORT id | LIMIT 20`
- Equality AND range AND bool: `FROM bench-products | WHERE (((category IS NOT NULL AND category == "Home") AND ((price IS NOT NULL AND price >= 100) AND price <= 200)) AND (isActive IS NOT NULL AND isActive == true)) | SORT id | LIMIT 20`
- Contains on keyword (name *Lamp*): `FROM bench-products | WHERE (name IS NOT NULL AND name LIKE "*Lamp*") | SORT id | LIMIT 20`
- Same word on text field (description: LIKE vs match): `FROM bench-products | WHERE (description IS NOT NULL AND description LIKE "*wireless*") | SORT id | LIMIT 20`
- Case-insensitive contains (name ~ lamp): `FROM bench-products | WHERE (name IS NOT NULL AND TO_LOWER(name) LIKE "*lamp*") | SORT id | LIMIT 20`
- Sort by price desc top 20, projected (id, name, price): `FROM bench-products | SORT price DESC, id | KEEP id, name, price | LIMIT 20`
- Group by category: count, avg price: `FROM bench-products | STATS cnt = COUNT(*), avg = AVG(price) BY category`
- Deep page: rows 10,001-10,020 by price (keyset / search_after): `FROM bench-products | WHERE ((price IS NOT NULL AND price > 50.93) OR ((price IS NOT NULL AND price == 50.93) AND (id IS NOT NULL AND id > 187222))) | SORT price, id | LIMIT 20`
