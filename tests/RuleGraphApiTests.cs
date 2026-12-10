using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Block = InventoryRuleSorter.RuleGraphV1.Block;
using Signal = InventoryRuleSorter.RuleGraphV1.Signal;

namespace SorterTests;

[TestClass]
public sealed class RuleGraphApiTests
{
    [TestMethod]
    public void MedicalGroupSortsItemsAndCanBeUsedAsADynamicTag()
    {
        var graph = new RuleGraphV1();
        int items = graph.Add(Block.Input, 16, 24);
        int medical = graph.AddPredicate("matches", "Category", "medical", 16, 144);
        int branch = graph.Add(Block.If, 240, 72);
        int include = graph.Add(Block.Include, 464, 24);
        graph.Connect(items, 0, branch, 0);
        graph.Connect(medical, 0, branch, 1);
        graph.Connect(branch, 0, include, 0);

        var rule = graph.BuildRule("Medical", "Triage");
        var condition = graph.BuildCondition();
        var tag = new CustomTag("Medical items", Array.Empty<string>(), condition);
        var profile = new SortProfile(new[] { rule }, new[] { tag });
        var wrench = new ItemInfo("wrench", "Wrench", null, true, "tool", null);
        var bandage = new ItemInfo("bandage", "Bandage", null, true, "medical", null);
        var gauze = new ItemInfo("gauze", "Gauze", null, true, "medical", null);
        CollectionAssert.AreEqual(new[] { bandage, gauze, wrench },
            InventorySortApi.Sort(new[] { wrench, bandage, gauze }, profile).ToArray());
        Assert.IsTrue(profile.HasCustomTag(bandage, tag.Name));
        Assert.IsFalse(profile.HasCustomTag(wrench, tag.Name));
        Assert.AreEqual("Triage", rule.DisplayName);
        Assert.AreEqual("Medical", rule.Groups.Single().Name);
        Assert.AreEqual(condition.Script, rule.Groups[0].Condition!.Script);
        Assert.AreEqual(condition.Script, graph.BuildScript());

        // Previously built rules and conditions are snapshots, even when a wire is replaced.
        graph.Connect(branch, 1, include, 0);
        var reversed = new SortProfile(new[] { graph.BuildRule("Other") });
        CollectionAssert.AreEqual(new[] { wrench, bandage }, InventorySortApi.Sort(new[] { bandage, wrench }, reversed).ToArray());
        Assert.IsTrue(profile.HasCustomTag(gauze, tag.Name));
    }

    [TestMethod]
    public void NestedModulePortsRouteExclusionsAndPreserveLayout()
    {
        var graph = new RuleGraphV1();
        int source = graph.Add(Block.Input, 12, 10);
        int damaged = graph.AddPredicate("tag", "damaged", x: 12, y: 112);
        int module = graph.AddModule("Filter", out var body, 222.5f, 64);
        int include = graph.Add(Block.Include, 442, 20);
        int exclude = graph.Add(Block.Exclude, 442, 120);

        int dataIn = body.AddInlet("Item", Signal.Data, 8, 16);
        int testIn = body.AddInlet("Reject?", Signal.Condition, 8, 160);
        int child = body.AddModule("Pass condition", out var nested, 190, 160);
        int innerIn = nested.AddInlet("In", Signal.Condition, 16, 40);
        int innerOut = nested.AddOutlet("Out", Signal.Condition, 208, 40);
        nested.Connect(innerIn, 0, innerOut, 0);
        int branch = body.Add(Block.If, 390, 64);
        int dataOut = body.AddOutlet("Rejected", Signal.Data, 580, 64);
        body.Connect(testIn, 0, child, innerIn);
        body.Connect(child, innerOut, branch, 1);
        body.Connect(dataIn, 0, branch, 0);
        body.Connect(branch, 0, dataOut, 0);
        graph.Connect(source, 0, include, 0);
        graph.Connect(source, 0, module, dataIn);
        graph.Connect(damaged, 0, module, testIn);
        graph.Connect(module, dataOut, exclude, 0);

        var rule = graph.BuildRule("Usable", descending: true);
        Assert.IsTrue(rule.Descending);
        var profile = new SortProfile(new[] { rule });
        var clean = new ItemInfo("clean", null, null, true, null, null);
        var broken = new ItemInfo("broken", null, null, true, null, null, tags: new[] { "damaged" });
        CollectionAssert.AreEqual(new[] { clean, broken }, InventorySortApi.Sort(new[] { broken, clean }, profile).ToArray());

        Assert.IsTrue(BlockGraphFile.TryOpen(rule.Groups[0].Condition!.Script, out var opened));
        var reopenedModule = opened.Find(module)!;
        Assert.AreEqual("Filter", reopenedModule.Name);
        Assert.AreEqual(222.5f, reopenedModule.X);
        Assert.AreEqual(64f, reopenedModule.Y);
        var reopenedNested = reopenedModule.Body!.Find(child)!.Body!;
        Assert.AreEqual(GraphSignal.Condition, reopenedNested.Find(innerIn)!.Signal);
        Assert.AreEqual("Out", reopenedNested.Find(innerOut)!.Name);
        Assert.IsTrue(reopenedNested.Edges.Any(e => e.From == innerIn && e.Output == 0 && e.To == innerOut && e.Input == 0));
    }

    [TestMethod]
    public void SourceConditionBranchTextAndRegexCompose()
    {
        // An unbound source is a draft; binding all items accepts every item.
        var all = new RuleGraphV1();
        int any = all.AddSource();
        all.BindCurrentItem(any);
        int everything = all.Add(Block.Include);
        all.Connect(any, 0, everything, 0);
        Assert.IsTrue(all.BuildCondition().Evaluate(_ => false));

        // A condition module passes only items that satisfy both its data input and its predicate.
        var filtered = new RuleGraphV1();
        int metal = filtered.AddSource();
        filtered.BindPredicate(metal, "tag", "metal");
        int tools = filtered.Add(Block.Condition);
        filtered.BindPredicate(tools, "role", "tool");
        int include = filtered.Add(Block.Include);
        filtered.Connect(metal, 0, tools, 0);
        filtered.Connect(tools, 0, include, 0);
        var condition = filtered.BuildCondition();
        Assert.IsFalse(condition.Evaluate(_ => false));
        Assert.IsFalse(condition.Evaluate(key => key == "tag:metal"));
        Assert.IsTrue(condition.Evaluate(key => key == "tag:metal" || key == "role:tool"));

        // Both branch outputs keep the incoming selection and split on the bound predicate.
        var split = new RuleGraphV1();
        int stock = split.AddSource();
        split.BindPredicate(stock, "tag", "stock");
        int branch = split.Add(Block.Branch);
        split.BindPredicate(branch, "tag", "metal");
        int yes = split.Add(Block.Include);
        int no = split.Add(Block.Exclude);
        split.Connect(stock, 0, branch, 0);
        split.Connect(branch, 0, yes, 0);
        split.Connect(branch, 1, no, 0);
        var routed = split.BuildCondition();
        bool Routed(bool inStock, bool isMetal) =>
            routed.Evaluate(key => key == "tag:stock" ? inStock : isMetal);
        Assert.IsTrue(Routed(true, true));
        Assert.IsFalse(Routed(true, false));
        Assert.IsFalse(Routed(false, true));
        Assert.IsFalse(Routed(false, false));

        // Text becomes static IDs; regex matches the raw text lines before that conversion.
        var text = new RuleGraphV1();
        int ids = text.AddText("  ore \nmetal");
        int regex = text.AddRegex();
        int pattern = text.AddText("^  ore $");
        int textInclude = text.Add(Block.Include);
        text.Connect(ids, 0, regex, 0);
        text.Connect(pattern, 0, regex, 1);
        text.Connect(regex, 0, textInclude, 0);
        var oreTag = new CustomTag("Ore", Array.Empty<string>(), text.BuildCondition());
        var textProfile = new SortProfile(Array.Empty<SortRule>(), new[] { oreTag });
        var ore = new ItemInfo("ore", null, null, true, null, null);
        var metalItem = new ItemInfo("metal", null, null, true, null, null);
        Assert.IsTrue(textProfile.HasCustomTag(ore, "Ore"));
        Assert.IsFalse(textProfile.HasCustomTag(metalItem, "Ore"));

        // A second data input can carry a text/static group; membership selects the branch.
        var membership = new RuleGraphV1();
        int memberSource = membership.AddSource();
        membership.BindCurrentItem(memberSource);
        int memberBranch = membership.Add(Block.Branch);
        int memberIds = membership.AddText("ore");
        int memberYes = membership.Add(Block.Include);
        int memberNo = membership.Add(Block.Exclude);
        membership.Connect(memberSource, 0, memberBranch, 0);
        membership.Connect(memberIds, 0, memberBranch, 1);
        membership.Connect(memberBranch, 0, memberYes, 0);
        membership.Connect(memberBranch, 1, memberNo, 0);
        var memberTag = new CustomTag("Listed", Array.Empty<string>(), membership.BuildCondition());
        var memberProfile = new SortProfile(Array.Empty<SortRule>(), new[] { memberTag });
        Assert.IsTrue(memberProfile.HasCustomTag(ore, "Listed"));
        Assert.IsFalse(memberProfile.HasCustomTag(metalItem, "Listed"));

        membership.SetBranchLogic(memberBranch, RuleGraphV1.BranchLogic.Not);
        var inverseTag = new CustomTag("NotListed", Array.Empty<string>(), membership.BuildCondition());
        var inverseProfile = new SortProfile(Array.Empty<SortRule>(), new[] { inverseTag });
        Assert.IsFalse(inverseProfile.HasCustomTag(ore, "NotListed"));
        Assert.IsTrue(inverseProfile.HasCustomTag(metalItem, "NotListed"));

        // Scope input 2 is optional; when wired it further restricts the match.
        var scope = new RuleGraphV1();
        int scopedIds = scope.AddText("ore\nmetal");
        int scopedRegex = scope.AddRegex();
        int scopedPattern = scope.AddText("^ore$");
        int scopeSource = scope.AddSource();
        scope.BindPredicate(scopeSource, "tag", "selected");
        int scopedInclude = scope.Add(Block.Include);
        scope.Connect(scopedIds, 0, scopedRegex, 0);
        scope.Connect(scopedPattern, 0, scopedRegex, 1);
        scope.Connect(scopeSource, 0, scopedRegex, 2);
        scope.Connect(scopedRegex, 0, scopedInclude, 0);
        var scopedTag = new CustomTag("Selected ore", Array.Empty<string>(), scope.BuildCondition());
        var scopedProfile = new SortProfile(Array.Empty<SortRule>(), new[] { scopedTag });
        var selectedOre = new ItemInfo("ore", null, null, true, null, null, tags: new[] { "selected" });
        Assert.IsTrue(scopedProfile.HasCustomTag(selectedOre, "Selected ore"));
        Assert.IsFalse(scopedProfile.HasCustomTag(metalItem, "Selected ore"));
        Assert.IsFalse(scopedProfile.HasCustomTag(new ItemInfo("ore", null, null, true, null, null), "Selected ore"));

        // Invalid bindings and out-of-graph node IDs are rejected before compiling.
        Assert.ThrowsExactly<ArgumentException>(() => scope.BindCurrentItem(scopedInclude));
        Assert.ThrowsExactly<ArgumentException>(() => scope.BindPredicate(scopedInclude, "tag", "x"));
        Assert.ThrowsExactly<ArgumentException>(() => scope.BindPredicate(9999, "tag", "x"));
        Assert.ThrowsExactly<ArgumentException>(() => scope.BindPredicate(scopeSource, "tag"));
    }

    [TestMethod]
    public void RejectsInvalidGraphArgumentsThroughPublicCalls()
    {
        var graph = new RuleGraphV1();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => graph.Add((Block)100));
        Assert.ThrowsExactly<ArgumentNullException>(() => graph.AddModule(null!, out _));
        Assert.ThrowsExactly<ArgumentException>(() => graph.AddPredicate("matches", "Category"));
        Assert.ThrowsExactly<ArgumentException>(() => graph.AddInlet("In", Signal.Data));
        graph.AddModule("Module", out var body);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.AddOutlet("Out", (Signal)100));
        Assert.ThrowsExactly<ArgumentException>(() => body.Add(Block.Include));
        Assert.ThrowsExactly<ArgumentException>(() => body.BuildScript());
        int input = graph.Add(Block.Input);
        int branch = graph.Add(Block.If);
        Assert.ThrowsExactly<ArgumentException>(() => graph.Connect(input, 0, branch, 9));
        // A blank canvas is a valid matches-nothing rule, but a wired terminal whose condition
        // input is still empty is an authoring error.
        Assert.IsFalse(new DynamicTagCondition(graph.BuildScript()).Evaluate(_ => true));
        int include = graph.Add(Block.Include);
        graph.Connect(branch, 0, include, 0);
        Assert.ThrowsExactly<ArgumentException>(() => graph.BuildScript());
        Assert.ThrowsExactly<ArgumentException>(() => graph.SetBranchLogic(include, RuleGraphV1.BranchLogic.Or));
        int modeBranch = graph.Add(Block.Branch);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => graph.SetBranchLogic(modeBranch, (RuleGraphV1.BranchLogic)100));
    }

    // The normal test project links the Core sources. Packaging sets the environment variable so
    // these same assertions also run on the actual netstandard2.1 DLL that will ship to callers.
    [TestMethod]
    public void ShippedApiAndV1RemainAdditivelyCompatible()
    {
        CheckSurface(typeof(RuleGraphV1).Assembly);
        string? path = Environment.GetEnvironmentVariable("INVENTORYRULESORTER_API_ASSEMBLY");
        if (string.IsNullOrEmpty(path)) return;
        var context = AssemblyLoadContext.GetLoadContext(typeof(RuleGraphV1).Assembly)!;
        var product = context.LoadFromAssemblyPath(path);
        Assert.AreEqual("InventoryRuleSorter, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null", product.FullName);
        CheckSurface(product);
    }

    private static void CheckSurface(Assembly assembly)
    {
        Type api = assembly.GetType("InventoryRuleSorter.InventorySortApi", throwOnError: true)!;
        Assert.IsTrue(api.IsVisible && api.IsAbstract && api.IsSealed);
        Assert.IsNotNull(api.GetProperty("CurrentProfile", BindingFlags.Public | BindingFlags.Static));
        RequireMethods(api,
            "static SortProfile get_CurrentProfile()",
            "static Void set_CurrentProfile(SortProfile value)",
            "static SortProfile GetCurrentProfile()",
            "static Void SetCurrentProfile(SortProfile profile)",
            "static SortRule LoadRuleFile(String filePath)",
            "static SortProfile LoadRuleDirectory(String directoryPath)",
            "static IReadOnlyList<ItemInfo> Sort(IEnumerable<ItemInfo> items, SortProfile profile=null)",
            "static IReadOnlyList<T> Sort<T>(IEnumerable<T> items, Func<T,ItemInfo> projection, SortProfile profile=null)");

        Type graph = assembly.GetType("InventoryRuleSorter.RuleGraphV1", throwOnError: true)!;
        Assert.IsTrue(graph.IsVisible && graph.IsSealed && !graph.IsAbstract);
        Assert.IsNotNull(graph.GetConstructor(Type.EmptyTypes));
        RequireMethods(graph,
            "Int32 Add(RuleGraphV1.Block kind, Single x=0, Single y=0)",
            "Int32 AddPredicate(String function, String first=\"\", String second=\"\", Single x=0, Single y=0)",
            "Int32 AddModule(String name, out RuleGraphV1 body, Single x=0, Single y=0)",
            "Int32 AddInlet(String name, RuleGraphV1.Signal signal, Single x=0, Single y=0)",
            "Int32 AddOutlet(String name, RuleGraphV1.Signal signal, Single x=0, Single y=0)",
            "Int32 AddSource(Single x=0, Single y=0)",
            "Int32 AddText(String text, Single x=0, Single y=0)",
            "Int32 AddRegex(Single x=0, Single y=0)",
            "Void BindCurrentItem(Int32 node)",
            "Void BindPredicate(Int32 node, String function, String first=\"\", String second=\"\")",
            "Void SetBranchLogic(Int32 node, RuleGraphV1.BranchLogic logic)",
            "Void Connect(Int32 from, Int32 output, Int32 to, Int32 input)",
            "String BuildScript()", "DynamicTagCondition BuildCondition()",
            "SortRule BuildRule(String groupName, String displayName=null, Boolean descending=False)");
        RequireEnum(graph, "Block", "Input=1", "Include=2", "Exclude=3", "If=4", "True=5", "False=6", "And=7", "Or=8", "Not=9",
            "Source=10", "Condition=11", "Branch=12", "Text=13", "Regex=14", "Equal=15", "NotEqual=16", "Conditional=17");
        RequireEnum(graph, "Signal", "Data=1", "Condition=2", "Text=3");
        RequireEnum(graph, "BranchLogic", "And=1", "Or=2", "Not=3");
    }

    private static void RequireEnum(Type owner, string name, params string[] baseline)
    {
        Type type = owner.GetNestedType(name, BindingFlags.Public)!;
        Assert.IsNotNull(type, name);
        Assert.IsTrue(type.IsEnum);
        Assert.AreEqual(typeof(int), Enum.GetUnderlyingType(type));
        var actual = type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => $"{field.Name}={field.GetRawConstantValue()}").ToArray();
        CollectionAssert.IsSubsetOf(baseline, actual, type.FullName);
    }

    // Parameter names, out/ref, optional defaults, generic arity and static/instance all matter to callers.
    // Compare a subset so additional overloads, enum values and types may ship in a compatible update.
    private static void RequireMethods(Type owner, params string[] baseline)
    {
        const BindingFlags flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        var actual = owner.GetMethods(flags).Select(method =>
        {
            var generic = method.GetGenericArguments();
            var suffix = generic.Length == 0 ? "" : "<" + string.Join(",", generic.Select(t => t.Name)) + ">";
            var args = method.GetParameters().Select(p =>
            {
                string modifier = p.IsOut ? "out " : p.ParameterType.IsByRef ? "ref " : "";
                var type = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
                string optional = p.IsOptional ? "=" + (p.DefaultValue switch
                {
                    null => "null", string s => "\"" + s + "\"", object v => Convert.ToString(v, CultureInfo.InvariantCulture),
                }) : "";
                return modifier + TypeName(type) + " " + p.Name + optional;
            });
            return (method.IsStatic ? "static " : "") + TypeName(method.ReturnType) + " " + method.Name + suffix +
                "(" + string.Join(", ", args) + ")";
        }).ToArray();
        foreach (string expected in baseline) CollectionAssert.Contains(actual, expected, $"{owner.FullName}: {expected}");

        string TypeName(Type type)
        {
            if (type.IsGenericParameter) return type.Name;
            string fullName = type.FullName!;
            if (type.IsGenericType) fullName = type.GetGenericTypeDefinition().FullName!.Split('`')[0];
            // Only abbreviate types in the product namespace and the specific framework types in the baseline.
            string name = type.Assembly == owner.Assembly && type.Namespace == "InventoryRuleSorter"
                ? fullName.Substring("InventoryRuleSorter.".Length).Replace('+', '.') : fullName switch
                {
                    "System.Boolean" or "System.Int32" or "System.Single" or "System.String" or "System.Void" or
                    "System.Func" or "System.Collections.Generic.IReadOnlyList" or "System.Collections.Generic.IEnumerable"
                        => fullName.Substring(fullName.LastIndexOf('.') + 1),
                    _ => fullName,
                };
            return type.IsGenericType ? name + "<" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + ">" : name;
        }
    }
}
