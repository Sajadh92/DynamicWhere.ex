# ElasticSpike

An experiment, not a product. It measures how much of DynamicWhere.ex works **unchanged** when its
`IQueryable<T>` extensions run over Elastic's LINQ to ES|QL provider instead of EF Core. Every case is a
DynamicWhere request run twice: against Elasticsearch, and against EF Core on Sqlite in memory, the
oracle. The library is referenced as a project and not modified. The project is not in
`DynamicWhere.ex.sln`.

## Start Elastic

```sh
colima status || colima start          # Docker on the Mac
cd experiments/ElasticSpike
docker compose up -d                   # single node 9.6.0, security off, port 9200, 512 MB heap
curl -s localhost:9200/_cluster/health # wait for green or yellow
```

Stop it with `docker compose down`.

## Run

```sh
export PATH="$HOME/.dotnet:$PATH"
dotnet run --project experiments/ElasticSpike
```

The run seeds 500 rows of each of Product, Order, Customer and Employee from a fixed seed into both
stores (Elastic indexes are dropped and recreated with explicit mappings), runs every case, and writes
`results/matrix.md` and `results/matrix.json`. If Elastic cannot be reached it still runs TRANSLATE for
every case and marks the other stages `skip`.

## Benchmark

```sh
dotnet run --project experiments/ElasticSpike -c Release -- bench
```

Seeds a separate index `bench-products` with 200,000 products (fixed seed, one shard, no replicas; skipped
when it already holds 200,000 documents) and times nine scenarios three ways, each returning the same top
20 rows: (a) a DynamicWhere request over LINQ to ES|QL, (b) the ES|QL text (a) renders, sent as a string,
(c) hand-written Query DSL through `SearchAsync`. 20 warmup and 200 measured runs per path; it also times
building and rendering (a) without a server. Writes `results/bench.md` and `results/bench.json`. The
matrix run is not affected. A single-node container on a laptop: only the relative numbers mean anything.

## Read the matrix

Each case has three stages:

- **translate**: `ToEsqlString()` renders the request's composable form (`Where`, `Filter`, `Summary`, …)
  without a server. `n/a` when the request has only a terminal form.
- **execute**: Elasticsearch runs it (the terminal method, such as `ToList(Filter)`, when the case has one).
- **match**: the rows equal what EF Core on Sqlite returns for the same request: the paging numbers, the
  row count, the order when the request orders, and every column.

The summary gives the pass rate per feature area and overall, and the distinct failure causes ranked by
how many cases each blocks. A case whose request the library refuses on Sqlite too is marked *fails on
EF Core too*: a limit of the library, not of Elastic.

Cases named `… [workaround]` apply a change in the spike, never in the library, and are counted apart:

- paging without `Skip`: take `page × size` rows, drop the earlier pages in memory;
- segments as one predicate: the sets' conditions combined with OR / AND / AND NOT instead of
  `Union` / `Intersect` / `Except`;
- date literals folded to constants before the provider sees them (`PartialEvaluator`).

Their oracle is the library's own answer on Sqlite, not the workaround run twice.

Cases in the area **FullText** are informational and counted nowhere: each runs `Contains` on the `text`
field and puts the row count beside what DSL `match` returns on the same field.

## Things that bear on the numbers

- **Client pinned to 9.5.4.** Every Elastic.Clients.Elasticsearch 9.6.x (Elastic.Esql 0.11.0) fails to
  read any ES|QL response, against a 9.6.0 and a 9.5.8 server alike: `Stream ended before "columns" array
  was fully read`. 9.5.3 and 9.5.4 read the same responses. Elastic.Esql 0.12.0 does not load under 9.6.2.
- **Sqlite runs with `PRAGMA case_sensitive_like = ON`**, or its LIKE would ignore case and EF Core's
  `StartsWith` / `EndsWith` would answer as the case-insensitive operators do.
- **The process runs in UTC**, as the seed is, so no local-time conversion separates the two stores.
- Floating values are compared to two decimals; dates to the second.

## Caveats that shape the numbers

- **Text matches agree because the oracle was made case-sensitive.** The Sqlite oracle runs with
  `PRAGMA case_sensitive_like = ON` (`Stores.cs`, `SqliteSource`). The case-sensitive text operators
  (`Equal`, `Contains`, `StartsWith`, …) match Elastic only because of it; SQL Server under its usual
  case-insensitive collation, or Sqlite left at its default, would return more rows and the Text area
  would not read 100%.
- **ES|QL `==` and `LIKE` on a keyword are case-sensitive.** The library's case-insensitive operators
  arrive as `TO_LOWER(field) LIKE …` / `TO_LOWER(field) == …`: a function evaluated on every row, with no
  analyzer or normalizer behind it, so no index structure helps.
- **`LIKE` on a `text` field matches the raw string, not tokens.** There is no full-text behaviour in this
  path: no word order freedom, no stemming, no case folding, no relevance. The FullText cases show it:
  `Contains "wireless premium"` finds 0 rows where `match` with `operator: and` finds 22; `Contains "items"`
  finds 0 where `match` with a stemming analyzer finds 500; `Contains "WIRELESS"` finds 0 where `match`
  finds 120. On 200,000 documents the same `LIKE` is also the slowest scenario in `results/bench.md`.
