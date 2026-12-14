using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

[TestClass]
public sealed class SimilarityScriptTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("return;")]
    [DataRow("return\n1;")]
    [DataRow("return (2 + ;")]
    [DataRow("return 2; return 0;")]
    [DataRow("while (true) {} return 0;")]
    [DataRow("return eval('2');")]
    [DataRow("return distance.constructor('return 0')();")]
    [DataRow("return distance('Name' + '');")]
    [DataRow("return distance(Name);")]
    [DataRow("return distance('Weight', 'Count');")]
    [DataRow("return distance('GetType');")]
    [DataRow("return distance('iconName');")]
    [DataRow("return -1;")]
    [DataRow("return 2 - 1;")]
    [DataRow("return 1 / 0;")]
    [DataRow("return '2' + 3;")]
    [DataRow("return NaN;")]
    [DataRow("return 1_000;")] // Modern syntax belongs in score(), never a bare disk body.
    [DataRow("return Infinity;")]
    [DataRow("return 1e309;")]
    [DataRow("return 1e308 + 1e308;")]
    [DataRow("return (1e308 * distance('Category')) * 2;")]
    public void RejectsMalformedUnsafeOrUnboundedScriptsAtCompileTime(string script)
    {
        var error = Assert.ThrowsExactly<FormatException>(() => SimilarityScript.Compile(script));
        StringAssert.Contains(error.Message, "line");
    }

    [TestMethod]
    public void RejectsOversizedSourceTokenCountAndNesting()
    {
        string longSource = "return 0; //" + new string('x', 16384);
        string manyTokens = "return " + string.Join(" + ", Enumerable.Repeat("1", 270)) + ";";
        string nested = "return " + new string('(', 60) + "1" + new string(')', 60) + ";";
        foreach (string script in new[] { longSource, manyTokens, nested })
            Assert.ThrowsExactly<FormatException>(() => SimilarityScript.Compile(script));
    }

    [TestMethod]
    public void ToolAndScoreHaveIndependentInputsScopesAndState()
    {
        var script = SimilarityScript.Compile("""
            function isTool(item) {
                function capable(q) { return q.toLowerCase() === 'drill'; }
                const fresh = !Object.hasOwn(Array.prototype, 'changed');
                Array.prototype.changed = true;
                return fresh && Object.keys(item.qualities).some(capable) && item.weight > 0
                    && typeof score === 'undefined' && typeof helper === 'undefined' && typeof distance === 'undefined'
                    && typeof System === 'undefined' && !('isTool' in globalThis) && !('item' in globalThis);
            }
            let calls = 0;
            function helper(n) { return n + calls++; }
            function score(distance) { const d = distance('Weight'); return helper(d); }
            """);
        var sample = new ItemInfo("", "", null, true, null, null, weight: 1,
            craftingQualities: new Dictionary<string, double> { ["Drill"] = 1 });
        Assert.IsTrue(script.IsTool(sample));
        Assert.IsTrue(script.IsTool(sample.WithCraftingRoles(CraftingRole.Material)));
        Assert.IsFalse(script.IsTool(Snapshot()));
        var features = new ItemFeatureDistance(sample);
        Assert.AreEqual(0d, script.Evaluate(features, features));
        Assert.AreEqual(0d, script.Evaluate(features, features));
        Assert.IsTrue(script.Equivalent(features, new ItemFeatureDistance(sample.WithIcon("new", 1))));
    }

    [TestMethod]
    public void AddingToolKeepsCompiledScoreAndRepeatedSnapshotClassificationAllocationFree()
    {
        var script = SimilarityScript.Compile("""
            function score(distance) { return 2 * distance('Weight'); }
            function isTool(item) { return item.weight === 2; }
            """);
        var item = Snapshot();
        var a = new ItemFeatureDistance(item);
        var b = new ItemFeatureDistance(Snapshot(nameof(ItemInfo.Weight)));
        Assert.IsTrue(script.IsTool(item));
        Assert.AreEqual(1d, script.Evaluate(a, b));
        long before = GC.GetAllocatedBytesForCurrentThread();
        double sum = 0;
        for (int i = 0; i < 256; i++)
            if (script.IsTool(item)) sum += script.Evaluate(a, b);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(256d, sum);
        Assert.AreEqual(0L, allocated, "A cached classification and a compiled weight formula need no JS allocations.");
    }

    [TestMethod]
    public void MissingToolEntryUsesBundledJavaScriptForNamedAndLegacyScores()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "rules");
        var bundled = InventorySortApi.LoadRuleDirectory(directory).Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity).Distance!;
        var named = SimilarityScript.Compile("function score(distance) { return 1; }");
        var legacy = SimilarityScript.Compile("return 1;");
        foreach (var (category, tag, expected) in new[] { ("", "", false), (" TOOL ", "", true), ("", "ToOl", true), ("tool", "Material", false) })
        {
            var item = new ItemInfo("arbitrary", "custom", "mod", false, category, null, tags: new[] { tag },
                craftingQualities: new Dictionary<string, double> { ["cutting"] = 1 }).WithCraftingRoles(CraftingRole.Tool);
            Assert.AreEqual(expected, SimilarityScript.IsDefaultTool(item));
            Assert.AreEqual(expected, bundled.IsTool(item));
            Assert.AreEqual(expected, named.IsTool(item));
            Assert.AreEqual(expected, legacy.IsTool(item));
        }
    }

    [TestMethod]
    [DataRow("function isTool() { return true; }")]
    [DataRow("function isTool(data) { return true; }")]
    [DataRow("function isTool(item, context) { return true; }")]
    [DataRow("async function isTool(item) { return true; }")]
    [DataRow("function* isTool(item) { yield true; }")]
    [DataRow("const isTool = item => true;")]
    [DataRow("function isTool(item) {} function isTool(item) {}")]
    public void InvalidToolDeclarationsFailAtCompileTime(string declaration)
    {
        var error = Assert.ThrowsExactly<FormatException>(() => SimilarityScript.Compile("function score(distance) { return 0; }\n" + declaration));
        StringAssert.Contains(error.Message, "line 2");
    }

    [TestMethod]
    [DataRow("return 1;")]
    [DataRow("return new Boolean(true);")]
    [DataRow("return;")]
    [DataRow("item.weight = 20; return true;")]
    [DataRow("while (true) {}")]
    [DataRow("throw new Error('classifier failed');")]
    public void ToolErrorsIdentifyTheClassifierAndSourceLine(string body)
    {
        var script = SimilarityScript.Compile("function score(distance) { return 1; }\nfunction isTool(item) { " + body + " }");
        var error = Assert.ThrowsExactly<FormatException>(() => script.IsTool(Snapshot()));
        StringAssert.Contains(error.Message, "isTool");
        StringAssert.Contains(error.Message, "line 2");
        var feature = new ItemFeatureDistance(Snapshot());
        Assert.AreEqual(1d, script.Evaluate(feature, feature));
    }

    [TestMethod]
    public void NamedProgramUsesLocalHelpersAndJintArithmeticWithoutRetainingState()
    {
        const string source = """
            let calls = 0;
            function twice(n) { return n * 2; }
            function score(distance) {
                const weight = distance('Weight');
                let total = 0;
                if (weight > 0) total = twice(Math.max(0, weight - 0.25));
                return total + calls++;
            }
            """;
        var script = SimilarityScript.Compile(source);
        var a = new ItemFeatureDistance(Snapshot());
        var b = new ItemFeatureDistance(Snapshot(nameof(ItemInfo.Weight)));
        var other = new ItemFeatureDistance(Snapshot(nameof(ItemInfo.Name)));
        Assert.IsTrue(script.Equivalent(a, other));
        Assert.IsFalse(script.Equivalent(a, b));
        Assert.AreEqual(0.5, script.Evaluate(a, b));
        Assert.AreEqual(0d, script.Evaluate(a, other));
        Assert.AreEqual(0.5, script.Evaluate(b, a));
    }

    [TestMethod]
    [DataRow("return '2';")]
    [DataRow("return true;")]
    [DataRow("return;")]
    [DataRow("return -1;")]
    [DataRow("return 0 / 0;")]
    [DataRow("return 1 / 0;")]
    [DataRow("while (true) {}")]
    public void JintChecksEachResultAndBoundsRunawayCode(string body)
    {
        var script = SimilarityScript.Compile("function score(distance) { " + body + " }");
        var item = new ItemFeatureDistance(Snapshot());
        Assert.ThrowsExactly<FormatException>(() => script.Evaluate(item, item));
    }

    [TestMethod]
    [DataRow("function other(distance) { return 0; }")]
    [DataRow("async function score(distance) { return 0; }")]
    [DataRow("function score(d) { return d('Weight'); }")]
    [DataRow("function score(distance) { return Math.random(); }")]
    [DataRow("function score(distance) { return isTool(1); } function isTool(item) { return true; }")]
    [DataRow("function score(distance) { const read = distance; return read('Weight'); }")]
    [DataRow("function score(distance) { return distance('Count' + ''); }")]
    [DataRow("function score(distance) { return distance('WillNotExist'); }")]
    [DataRow("function score(distance) { Math.abs = score; return 0; }")]
    public void NamedProgramsRejectInvalidEntriesAmbientStateAndDynamicFields(string source)
    {
        Assert.ThrowsExactly<FormatException>(() => SimilarityScript.Compile(source));
    }

    [TestMethod]
    public void EditingWeightsReversesPreferenceWithinTheSameCategory()
    {
        static ItemFeatureDistance Item(double weight, int value) =>
            new(new ItemInfo("kit", "Tool", null, true, "tool", null, weight: weight, value: value));
        var anchor = Item(1, 1);
        var sameWeight = Item(1, 2);
        var sameValue = Item(2, 1);
        var weightFirst = SimilarityScript.Compile("/* lightness */ return (2 + 4) * distance('Weight') + distance(\"Value\");");
        var valueFirst = SimilarityScript.Compile("return distance('Weight') + 2 * 3 * distance('Value');");
        Assert.AreEqual(0.5, weightFirst.Evaluate(anchor, sameWeight));
        Assert.AreEqual(3.0, weightFirst.Evaluate(anchor, sameValue));
        Assert.AreEqual(3.0, valueFirst.Evaluate(anchor, sameWeight));
        Assert.AreEqual(0.5, valueFirst.Evaluate(anchor, sameValue));
    }

    [TestMethod]
    public void EquivalenceUsesAllReferencedFieldsIncludingZeroWeightTerms()
    {
        var a = new ItemFeatureDistance(Snapshot());
        var differentWeight = new ItemFeatureDistance(Snapshot(nameof(ItemInfo.Weight)));
        var differentName = new ItemFeatureDistance(Snapshot(nameof(ItemInfo.Name)));
        var script = SimilarityScript.Compile("return 7 + distance('Count') * distance('Weight') + 0 * distance('Weight');");
        Assert.AreEqual(7.0, script.Evaluate(a, differentWeight));
        Assert.IsFalse(script.Equivalent(a, differentWeight));
        Assert.IsTrue(script.Equivalent(a, differentName));
        Assert.IsTrue(SimilarityScript.Compile("return 7;").Equivalent(a, differentWeight));
    }

    [TestMethod]
    [DataRow(2.0, 4.0, 0.5)]
    [DataRow(-2.0, -4.0, 0.5)]
    [DataRow(double.MaxValue, -double.MaxValue, 1.0)]
    [DataRow(double.MaxValue, double.MaxValue, 0.0)]
    [DataRow(double.Epsilon, 2 * double.Epsilon, 0.5)]
    [DataRow(-0.0, 0.0, 0.0)]
    [DataRow(double.NaN, double.PositiveInfinity, 0.0)]
    [DataRow(double.NegativeInfinity, 1.0, 1.0)]
    public void NumericDistancesAreSymmetricAndFinite(double a, double b, double expected)
    {
        static ItemInfo Weighted(double value) => new(null, null, null, true, null, null, weight: value);
        AssertDistance(Weighted(a), Weighted(b), nameof(ItemInfo.Weight), expected);
    }

    [TestMethod]
    public void CollectionsCompareMembershipAndAmountsIndependentlyOfCaseOrOrder()
    {
        var a = new ItemInfo(null, null, null, true, null, null, tags: new[] { "red", "Blue", "RED" },
            craftingQualities: new Dictionary<string, double> { ["cut"] = -2, ["hammer"] = 1 })
            .WithRuntimeState(liquidContents: new Dictionary<string, double> { ["water"] = 2, ["oil"] = 3 })
            .WithLiquidQualities(_ => new[] { "heat", "cool" }).WithCraftingRoles(CraftingRole.Tool | CraftingRole.Material);
        var b = new ItemInfo(null, null, null, true, null, null, tags: new[] { "BLUE", "green" },
            craftingQualities: new Dictionary<string, double> { ["DRILL"] = 1, ["CUT"] = -4 })
            .WithRuntimeState(liquidContents: new Dictionary<string, double> { ["salt"] = 8, ["WATER"] = 1 })
            .WithLiquidQualities(_ => new[] { "COOL", "wash" }).WithCraftingRoles(CraftingRole.Material);
        AssertDistance(a, b, nameof(ItemInfo.Tags), 2.0 / 3);
        AssertDistance(a, b, nameof(ItemInfo.CraftingQualities), 2.5 / 3);
        AssertDistance(a, b, nameof(ItemInfo.LiquidContents), 2.5 / 3);
        AssertDistance(a, b, nameof(ItemInfo.LiquidQualities), 2.0 / 3);
        AssertDistance(a, b, nameof(ItemInfo.CraftingRoles), 0.5);
    }

    [TestMethod]
    public void TextAndIconDistancesPreservePunctuationAndUnicodeCodePoints()
    {
        static ItemInfo Text(string value) => new ItemInfo(value, value, null, true, value, null).WithIcon(value, null);
        foreach (string field in new[] { nameof(ItemInfo.Id), nameof(ItemInfo.Name), nameof(ItemInfo.IconName) })
        {
            AssertDistance(Text(" a_药 "), Text("A_药"), field, 0);
            AssertDistance(Text("药+"), Text("药-"), field, 2.0 / 3);
            AssertDistance(Text("😀"), Text("😃"), field, 1);
        }
        AssertDistance(Text(" a_药 "), Text("A_药"), nameof(ItemInfo.Category), 0);
        AssertDistance(Text("药+"), Text("药-"), nameof(ItemInfo.Category), 1);
    }

    [TestMethod]
    public void MissingFeaturesMatchEachOtherAndDifferFromPresentValues()
    {
        var empty = new ItemInfo(null, null, null, true, null, null);
        var otherEmpty = new ItemInfo(" ", null, null, true, " ", null, weight: double.NaN).WithIcon(" ", -1);
        var full = Snapshot();
        foreach (var property in typeof(ItemInfo).GetProperties())
        {
            AssertDistance(empty, otherEmpty, property.Name, 0);
            if (property.Name != nameof(ItemInfo.IsVanilla)) AssertDistance(empty, full, property.Name, 1);
        }
    }

    [TestMethod]
    public void BundledScorerIgnoresItemIdAndWeightsAllOtherSnapshotFields()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "rules");
        var shipped = InventorySortApi.LoadRuleDirectory(directory).Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity).Distance!;
        var baseline = new ItemFeatureDistance(Snapshot());
        double baselineScore = shipped.Evaluate(baseline, baseline);
        var properties = typeof(ItemInfo).GetProperties();
        foreach (var property in properties)
        {
            string field = property.Name;
            Assert.IsTrue(ItemFeatureDistance.Supports(field), field);
            var changed = new ItemFeatureDistance(Snapshot(field));
            Assert.IsTrue(baseline.Difference(changed, field) > 0, field);
            foreach (var other in properties)
                if (other.Name != field) Assert.AreEqual(0.0, baseline.Difference(changed, other.Name), $"{field} also changed {other.Name}");
            if (field == nameof(ItemInfo.Id))
            {
                Assert.IsTrue(shipped.Equivalent(baseline, changed), field);
                Assert.AreEqual(baselineScore, shipped.Evaluate(baseline, changed), field);
            }
            else
            {
                Assert.IsFalse(shipped.Equivalent(baseline, changed), field);
                Assert.IsTrue(shipped.Evaluate(baseline, changed) > baselineScore, field);
            }
        }
    }

    private static void AssertDistance(ItemInfo a, ItemInfo b, string field, double expected)
    {
        var left = new ItemFeatureDistance(a);
        var right = new ItemFeatureDistance(b);
        double forward = left.Difference(right, field);
        double reverse = right.Difference(left, field);
        Assert.IsTrue(forward is >= 0 and <= 1 && reverse is >= 0 and <= 1, field);
        Assert.AreEqual(expected, forward, 1e-12, field);
        Assert.AreEqual(expected, reverse, 1e-12, field);
    }

    // Supply every public feature. A variant changes exactly the named field, including those
    // whose default values would otherwise be derived from liquid amounts or IDs.
    private static ItemInfo Snapshot(string? changedField = null)
    {
        T Pick<T>(string field, T original, T changed) => changedField == field ? changed : original;
        return new ItemInfo(Pick(nameof(ItemInfo.Id), "kit", "abc"), Pick(nameof(ItemInfo.Name), "Tool", "Box"),
            Pick(nameof(ItemInfo.ModName), "Base", "Addon"), Pick(nameof(ItemInfo.IsVanilla), true, false),
            Pick(nameof(ItemInfo.Category), "tool", "food"), Pick(nameof(ItemInfo.EquipmentSlot), "hand", "head"),
            Pick(nameof(ItemInfo.Weight), 2, 4), Pick(nameof(ItemInfo.Value), 8, 4),
            Pick(nameof(ItemInfo.Condition), 1, 0.5), Pick(nameof(ItemInfo.Count), 1, 3),
            Pick(nameof(ItemInfo.RegistryOrder), 1, 2), Pick(nameof(ItemInfo.ModId), "base", "addon"),
            new[] { Pick(nameof(ItemInfo.Tags), "metal", "wood") }, Pick(nameof(ItemInfo.Wearable), true, false),
            new Dictionary<string, double> { ["cut"] = Pick(nameof(ItemInfo.CraftingQualities), 1, 2) })
            .WithRuntimeState(Pick(nameof(ItemInfo.AmmoRounds), 1, 2), Pick(nameof(ItemInfo.AmmoMaxRounds), 3, 5),
                Pick(nameof(ItemInfo.AmmoType), "round", "bolt"), Pick(nameof(ItemInfo.BatteryCharge), 2, 3),
                Pick(nameof(ItemInfo.BatteryMaxCharge), 4, 5), Pick(nameof(ItemInfo.BatteryType), "cell", "pack"),
                Pick(nameof(ItemInfo.LiquidTotal), 2, 1), Pick(nameof(ItemInfo.LiquidCapacity), 5, 6),
                new Dictionary<string, double> { ["water"] = Pick(nameof(ItemInfo.LiquidContents), 2, 1) })
            .WithLiquidQualities(_ => new[] { Pick(nameof(ItemInfo.LiquidQualities), "cool", "wash") })
            .WithCraftingRoles(Pick(nameof(ItemInfo.CraftingRoles), CraftingRole.Tool, CraftingRole.Material))
            .WithWearableVisualOffset(Pick(nameof(ItemInfo.WearableVisualOffset), 4, 5))
            .WithIcon(Pick(nameof(ItemInfo.IconName), "kit_blue", "tin_red"), Pick(nameof(ItemInfo.IconAspect), 1, 2),
                Pick(nameof(ItemInfo.IconShape), "wide:upper", "compact:center"));
    }
}
