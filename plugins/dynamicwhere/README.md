# DynamicWhere.ex for Claude

**Claude writes DynamicWhere.ex code from the library's own reference, not from memory.**

[DynamicWhere.ex](https://doc.dynamicwhere.com) is a free .NET library that turns one JSON shape from your front end into a filtered, sorted, paged, joined or grouped Entity Framework Core query. It also has field-level policies that decide, per caller, what may be filtered, sorted, selected and seen.

This plugin gives Claude the library's complete reference as one skill. It covers every public type and member of the four packages, the JSON on the wire, every error string, and the traps that compile and are quietly wrong. The reference is split by topic, so Claude opens only the files a task needs.

## Who it is for

.NET developers who use DynamicWhere.ex, or are adding it to an ASP.NET Core and EF Core project (.NET 6 to 10).

## Install

From Claude's plugin directory, or in Claude Code straight from this repository:

```text
/plugin install dynamicwhere --marketplace Sajadh92/DynamicWhere.ex
```

## Try it

The skill loads by itself when a task involves DynamicWhere.ex. Ask in your own words:

- "Add a search endpoint for `Product` that takes a DynamicWhere.ex `Filter` as JSON, with paging and sorting."
- "Write the JSON body for: orders over 1,000 from this year, grouped by customer, with the total of each."
- "Join `Orders` to `Customers` with DynamicWhere.ex. There is no navigation property between them."
- "Hide `Salary` from everyone but HR, and mask `Phone`, with DynamicWhere.ex policies."
- "My DynamicWhere.ex call throws this error. What raises it, and how do I fix it?"

In Claude Code you can also call it by name: `/dynamicwhere:dynamicwhere`.

## What is inside

| Topic | What Claude can look up |
| --- | --- |
| Queries | `Filter`, `Segment` and `Summary`, conditions, operators, field paths, sorting and paging |
| Joins and grouping | Joins without navigation properties, group by, aggregates, having |
| JSON | The wire format, value types and ready recipes |
| Policies | Attributes, runtime rules, masking, rule stores, the admin API |
| Errors | Every error string and policy error code, with its cause |
| Upgrades | What changed in each version, and the limits that are by design |

## What it runs, sends and changes

Nothing. The plugin is Markdown files only: no hooks, scripts, commands, agents or MCP servers. It makes no network request, collects no data and needs no account or key. Claude reads the files and writes code under your usual permissions.

The skill lists the `dotnet add package` commands that install the library from NuGet. Claude runs one only as part of your task, and the usual permission prompt applies.

## If something looks wrong

- **The skill did not load.** Name the library in your prompt ("use DynamicWhere.ex"), or call the skill by name.
- **A member Claude used does not exist in your project.** The plugin has the same version number as the library it describes. Compare it with the package version in your `.csproj`, and update the older of the two.
- **Anything else.** [Open an issue](https://github.com/Sajadh92/DynamicWhere.ex/issues) with your prompt and the package version.

## More free plugins from us

This is our own promotion: we, [Jamkhana LLC](https://jamkhana.com), make these two as well. Each one works alone, and you do not need them here.

- **[Abo Fles](https://abofles.com)** picks the model and effort for every Claude Code subagent, and ends the task with a receipt in real tokens and dollars. For anyone who runs agents. [On Claude Marketplace](https://claude.com/marketplace/plugins/abo-fles)
- **[uixmap](https://uixmap.com)** studies your product, then designs every page as a board: one HTML file that lives in your repository. For when the design comes before the code. [On Claude Marketplace](https://claude.com/marketplace/plugins/uixmap-ui-ux-design-boards)

## Links

[Documentation](https://doc.dynamicwhere.com) · [NuGet](https://www.nuget.org/packages/DynamicWhere.ex) · [Source](https://github.com/Sajadh92/DynamicWhere.ex) · [Privacy](https://doc.dynamicwhere.com/privacy/) · [Terms](https://doc.dynamicwhere.com/terms/)

MIT license. Published by [Jamkhana LLC](https://jamkhana.com). DynamicWhere.ex is written by Sajjad H. Al-Khafaji. Not made or endorsed by Anthropic or Microsoft.
