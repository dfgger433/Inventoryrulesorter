# Using the block graph API from another mod

[Guide](README.md) · [简体中文](../zh_cn/GRAPH-API.md)

Release **0.1.0** includes `InventoryRuleSorter.RuleGraphV1` and its source, condition, text and regex blocks. Reference `InventoryRuleSorter.dll` from the release package and declare `[BepInDependency("casualtiesunknown.inventoryrulesorter", "0.1.0")]` on your plugin class. Early development builds with the same version number did not include this API.

Once you have added the blocks and connected them, you can use the same graph as a sorting rule or a custom tag. This API lets existing mods build conditions in memory. For new rules in the game or on disk, use a standard JavaScript function named `matches(item, context)`.

## Example 1: Put medical supplies first

This example sorts the caller's own list. The `If` block receives the items on its data input and `matches("Category", "medical")` on its condition input. Only items on the true path enter the medical group. Tied items retain their input order.

```csharp
using System;
using InventoryRuleSorter;
using Block = InventoryRuleSorter.RuleGraphV1.Block;

var graph = new RuleGraphV1();
int items = graph.Add(Block.Input, 16, 24);
int medical = graph.AddPredicate("matches", "Category", "medical", 16, 144);
int branch = graph.Add(Block.If, 240, 72);
int include = graph.Add(Block.Include, 464, 24);
graph.Connect(items, 0, branch, 0);
graph.Connect(medical, 0, branch, 1);
graph.Connect(branch, 0, include, 0);

SortRule rule = graph.BuildRule("Medical", displayName: "First aid first");
var profile = new SortProfile(new[] { rule });
var wrench = new ItemInfo("wrench", "Wrench", null, true, "tool", null);
var bandage = new ItemInfo("bandage", "Bandage", null, true, "medical", null);
var ordered = InventorySortApi.Sort(new[] { wrench, bandage }, profile);
// ordered[0] is the bandage; ordered[1] is the wrench.

DynamicTagCondition condition = graph.BuildCondition();
var tag = new CustomTag("First aid", Array.Empty<string>(), condition);
var tagged = new SortProfile(Array.Empty<SortRule>(), new[] { tag });
bool acceptsBandage = tagged.HasCustomTag(bandage, "First aid"); // true
```

`BuildRule(groupName, displayName, descending)` creates a `SortRule` with a single group. For several priorities, pass each graph's `BuildCondition()` result to `new RuleGroup(name, condition)` and pass those groups, in order, to `new SortRule(groups)`.

`BuildScript()` returns the programmatic representation for V1 clients. For new rules that need to persist, use `DynamicTagCondition.FromJavaScript(source)` with a named `matches` function. The disk loader skips old layout scripts. Compiled rules and conditions are snapshots: edits to the builder take effect the next time you compile. References to tags, rules and rule groups bind by name when you create a `SortProfile`. See [predicates and script format](DYNAMIC-TAGS.md) and [rule file format](RULE-JSON.md).

## Example 2: Nest modules and exclude damaged items

An item enters the group only if it reaches at least one `Include` and no `Exclude`. Here, all items go to `Include`, while the result of testing the `damaged` tag goes to the filter module. The module sends damaged items to `Exclude`. Even though they reach both terminals, exclusion takes precedence.

```csharp
using InventoryRuleSorter;
using Block = InventoryRuleSorter.RuleGraphV1.Block;
using Signal = InventoryRuleSorter.RuleGraphV1.Signal;

var graph = new RuleGraphV1();
int source = graph.Add(Block.Input, 12, 10);
int damaged = graph.AddPredicate("tag", "damaged", x: 12, y: 112);
int filter = graph.AddModule("Filter", out var body, 222.5f, 64);
int include = graph.Add(Block.Include, 442, 20);
int exclude = graph.Add(Block.Exclude, 442, 120);

int dataIn = body.AddInlet("Items", Signal.Data, 8, 16);
int testIn = body.AddInlet("Exclude?", Signal.Condition, 8, 160);
int pass = body.AddModule("Pass condition through", out var nested, 190, 160);
int nestedIn = nested.AddInlet("In", Signal.Condition, 16, 40);
int nestedOut = nested.AddOutlet("Out", Signal.Condition, 208, 40);
nested.Connect(nestedIn, 0, nestedOut, 0);

int branch = body.Add(Block.If, 390, 64);
int rejected = body.AddOutlet("Excluded items", Signal.Data, 580, 64);
body.Connect(testIn, 0, pass, nestedIn);
body.Connect(pass, nestedOut, branch, 1);
body.Connect(dataIn, 0, branch, 0);
body.Connect(branch, 0, rejected, 0);

graph.Connect(source, 0, include, 0);
graph.Connect(source, 0, filter, dataIn);
graph.Connect(damaged, 0, filter, testIn);
graph.Connect(filter, rejected, exclude, 0);
SortRule rule = graph.BuildRule("Usable items");
```

## Example 3: Conditions, text and regex

A source created by `AddSource` starts unbound. Call `BindCurrentItem` to pass every item or `BindPredicate` to pass only matching items. For example, `matches("HasLiquid", "true")` selects items containing liquid. A text block outputs data as a static list of item IDs, one per line. A text input, such as the pattern port on a regex block, receives the original text instead. Regex ports are numbered from `0`: input `0` takes the content, input `1` takes the pattern and input `2` is the optional scope.

```csharp
using InventoryRuleSorter;
using Block = InventoryRuleSorter.RuleGraphV1.Block;

var graph = new RuleGraphV1();
int metal = graph.AddSource(12, 12);
graph.BindPredicate(metal, "tag", "metal"); // Bind the filter directly to the source.
int pattern = graph.AddText("^ore", 12, 220);
int regex = graph.AddRegex(460, 120);
int include = graph.Add(Block.Include, 700, 120);
graph.Connect(metal, 0, regex, 0);   // Data input: match against item fields.
graph.Connect(pattern, 0, regex, 1); // Text input: regex pattern.
graph.Connect(regex, 0, include, 0);
SortRule rule = graph.BuildRule("Metal ores");

// Connecting text directly to a data port supplies a static ID list.
var ids = new RuleGraphV1();
int text = ids.AddText("machete\n  knife ");
int terminal = ids.Add(Block.Include);
ids.Connect(text, 0, terminal, 0);
DynamicTagCondition condition = ids.BuildCondition(); // textIds("machete\n  knife ")
```

Connecting a scope to input `2` produces the condition “content matches && item is in scope”. **Leaving input `2` disconnected imposes no scope restriction.** There is no implicit item ID filter. If input `0` is text, the pattern runs against each nonempty original line, preserving spaces, and matching lines become a static ID list. If input `0` is item data, the pattern runs against all fields.

## Nodes and ports

`Connect(from, output, to, input)` connects two nodes in the same graph. One output can feed several inputs. A valid new connection replaces the previous wire on that input. Port types must be compatible and the graph must remain acyclic. A node ID is local to the builder that returned it. Inside a module, the IDs returned by `AddInlet` and `AddOutlet` also serve as port numbers on the parent graph. Keep those IDs when naming, positioning and wiring the module's interface.

| Block | Inputs | Outputs |
| --- | --- | --- |
| `Block.Input` (root) | None | `0` current item data |
| `AddSource(...)` / `Block.Source` (root) | None | `0` bound item data; compilation fails if the source is needed but unbound |
| `Block.Include` / `Block.Exclude` (root) | `0` data | None |
| `Block.Condition` (legacy, no longer offered on new canvases) | `0` data | `0` items present in the input and matching the bound predicate |
| `Block.Branch` (legacy, no longer offered on new canvases) | `0` data, `1` condition (text/static group, data or another condition) | `0` matching input items, `1` nonmatching input items |
| `Block.If` (legacy) | `0` data, `1` condition | `0` data when true, `1` data when false |
| `Block.Text` / `AddText(...)` | None | `0` data: one static item ID per line; a regex text port receives the original text |
| `Block.Regex` / `AddRegex(...)` | `0` content (data or text), `1` pattern text, `2` optional scope data | `0` matching content (data) |
| `AddPredicate(...)` / `Block.True` / `Block.False` | None | `0` condition |
| `Block.And` / `Block.Or` (logic gates) | `0` condition, `1` condition | `0` condition |
| `Block.Not` (logic gate) | `0` condition | `0` condition |
| `Block.Equal` / `Block.NotEqual` (`===` / `!==`) | `0` condition, `1` condition | `0` condition |
| `Block.Conditional` (`? :`) | `0` test, `1` then, `2` else | `0` condition |
| `AddInlet(...)` (inside a module) | From parent graph | Internal `0`, type set by `Signal` |
| `AddOutlet(...)` (inside a module) | Internal `0`, type set by `Signal` | To parent graph |
| `AddModule(...)` | Node IDs of the module's inlets | Node IDs of the module's outlets |

`Signal` is `Data`, `Condition` or `Text`. Data and condition ports can connect to each other: both represent membership tests for each item. Text inputs accept only a `Text` signal or a text block's output and preserve the original text. `AddPredicate(function, first, second, x, y)` takes literal string arguments. `hasQuality` takes none; `tag`, `quality`, `role`, `group` and `rule` take one each; `matches` and `ruleGroup` take two each. `x` and `y` are finite floating-point coordinates on the current canvas, both defaulting to `0`.

New source, condition and branch blocks start unbound. Use `BindCurrentItem(node)` to pass all items through a source, or `BindPredicate(node, ...)` to bind a built-in test to a source, condition or branch. If a condition or branch has a predicate but no data input, compiling that path reports the missing data. Branch input `1` accepts a condition from text, a static group, data or another block. The true output carries the matching subset of the incoming data, and the false output carries the remainder.

`SetBranchLogic(node, ...)` selects `BranchLogic.And` (default), `Or` or `Not` for `Block.Branch`. When both a bound predicate and a condition input are present, `Not` means “the predicate is true and the input condition is false”. With one condition, AND and OR are equivalent and NOT inverts it. Logic gates and filtered subsets can wire directly to `Include` or `Exclude`. Legacy `Block.If` and `Block.Branch` still compile.

Call `BuildScript()`, `BuildCondition()` or `BuildRule()` on the outermost builder. A graph with no terminals compiles to `return false;` and matches nothing. Once you add terminals, connect data to at least one. The compiler checks the inputs needed by tracing back from connected terminals. Connecting only `Exclude` admits no items. Invalid nodes, ports, arguments or graphs exceeding the limits throw `ArgumentException` or a subclass during construction, wiring or compilation.

## Compatibility policy

`V1` is the graph API's major version. Updates may add types, methods, overloads and enum members. Published members retain their signatures, parameter names, defaults, numeric enum values and port semantics. Breaking changes require a new major-version entry point such as `RuleGraphV2`, so existing mods can keep using `RuleGraphV1`. Store the entire script string when archiving a graph for V1 clients. The builder manages the internal encoding of layout comments.

The assembly identity remains `InventoryRuleSorter, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null`. The plugin and assembly versions are maintained separately. Packaging tests check the actual packaged DLL for that identity, the published graph builder and enum signatures, and the `InventorySortApi` active profile property, profile accessors, rule file and directory readers and both `Sort` overloads. Behavior tests exercise these examples by sorting items, matching dynamic tags and reopening layouts. The repository's `scripts/Test-PublicApi.ps1` also checks the public API extracted from the 0.1.0 DLL against `tests/public-api-v1.txt`, including `GameItemCatalog`, constructors and enums.
