using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryRuleSorter.Tests;

[TestClass]
public sealed class ProfileOutlineTests
{
    private static ItemInfo Row(string id, string mod, string category, bool vanilla = false) =>
        new(id, id, "Shared display name", vanilla, category, null, modId: mod);

    [TestMethod]
    public void EveryFieldUsesTheSortersDefinitionOfATie()
    {
        var a = Row("Aa", "native", "Medic", true);
        var b = Row("aa", "another-vanilla-source", "medic", true);
        var c = Row("aa", "mod:1", "medic");
        var d = Row("AA", "mod:2", "medic");
        var e = new ItemInfo("shared", "Original", "Another name", false, "Water", "head", 7.2, 4, .7, 2, 35, "mod:1");
        var wet = e.WithRuntimeState(2, 4, "9mm", 2, 5, "cell", 3, 11, new[] { KeyValuePair.Create("water", 3d) });
        var clean = wet.WithLiquidQualities(_ => new[] { "drink" });
        var less = e.WithRuntimeState(liquidContents: new[] { KeyValuePair.Create("WATER", 1d) });
        var empty = c.WithRuntimeState(liquidTotal: 0);
        var rows = new[] { a, b, c, d, e, wet, clean, less, empty, Row(" ", "mod:2", "\t"), Row("\t", "mod:2", " ") };
        var first = new RuleGroup("Med", new Dictionary<RuleMatchField, IReadOnlyList<string>> { [RuleMatchField.Category] = new[] { "medic" } });
        var second = new RuleGroup("Script", DynamicTagCondition.FromJavaScript("function matches(stack) {return stack.equipmentSlot === 'head';}"));
        foreach (RuleKind kind in Enum.GetValues(typeof(RuleKind)))
        {
            if (kind == RuleKind.VisualSimilarity) continue; // visual ordering deliberately has finer path/strength ties than UI bands
            var rule = kind == RuleKind.Group ? new SortRule(new[] { first, second }) : new SortRule(kind, descending: true);
            var profile = new SortProfile(new[] { rule });
            var cmp = RuleSorter.CreateComparer(profile, rows);
            foreach (var left in rows) foreach (var right in rows)
                Assert.AreEqual(cmp.Compare(left, right) == 0, OutlinePage.Value(left, rule, profile) == OutlinePage.Value(right, rule, profile), kind.ToString());
        }
    }

    [TestMethod]
    public void OuterModAndInnerCategorySurviveWrappingFilteringAndProfileSwitch()
    {
        var rows = new[] { Row("a", "m", "tool"), Row("b", "m", "tool"), Row("c", "m", "food"), Row("d", "m", "food"), Row("e", "n", "food") };
        var profile = new SortProfile(new[] { new SortRule(RuleKind.ModName), new SortRule(RuleKind.Category) });
        int reads = 0;
        ItemInfo Describe(ItemInfo item) { reads++; return item; }
        var cache = new OutlinePageCache();
        var page = cache.Get(profile, rows, 0, 5, 3, Describe);
        Assert.AreSame(page, cache.Get(profile, rows, 0, 5, 3, Describe));
        Assert.AreEqual(5, reads);
        var modEdge = page.Strokes.Single(s => s.Cell == 0 && s.Edge == GroupEdges.Left && s.Depth == 0);
        var categoryEdge = page.Strokes.Single(s => s.Cell == 0 && s.Edge == GroupEdges.Bottom);
        Assert.AreEqual(1, categoryEdge.Depth, "The cell below belongs to the same mod but another category.");
        Assert.IsTrue(categoryEdge.Insets.HasFlag(GroupEdges.Left));
        Assert.IsFalse(categoryEdge.Insets.HasFlag(GroupEdges.Bottom), "The interior divider meets the inset child outline at its corner.");
        Assert.IsTrue(page.Strokes.Any(s => s.Cell == 0 && s.Edge == GroupEdges.Left && s.Inset));
        var singleMod = cache.Get(profile, rows, 1, 3, 2, Describe);
        Assert.AreEqual(modEdge.Color, singleMod.Strokes.Single(s => s.Cell == 0 && s.Edge == GroupEdges.Left && s.Depth == 0).Color);
        Assert.AreEqual(categoryEdge.Color, singleMod.Strokes.Single(s => s.Cell == 0 && s.Edge == GroupEdges.Right).Color);
        var filtered = new[] { rows[0], rows[3] };
        var subset = cache.Get(profile, filtered, 0, 2, 2, Describe);
        Assert.IsTrue(subset.Strokes.Any(s => s.Cell == 0 && s.Edge == GroupEdges.Right && s.Depth == 1));
        var changed = new SortProfile(new[] { new SortRule(RuleKind.ModName) });
        var sameRowsNewProfile = cache.Get(changed, filtered, 0, 2, 2, Describe);
        Assert.IsFalse(sameRowsNewProfile.Strokes.Any(s => s.Cell == 0 && s.Edge == GroupEdges.Right));
        Assert.AreSame(OutlinePage.Empty, cache.Get(SortProfile.Empty, filtered, 0, 2, 2, _ => throw new InvalidOperationException()));
    }

    [TestMethod]
    public void VisualInModUsesTheSelectedScriptButDoesNotSeparateToolStrengths()
    {
        ItemInfo Tool(string mod, double level, double weight) => new("part", "part", "Shared", false,
            "material", null, weight: weight, modId: mod, craftingQualities: new[] { KeyValuePair.Create("cutting", level) });
        var script = SortRule.VisualSimilarity("function score(distance) {return 0;} function isTool(item) { return item.weight === 2; }");
        var profile = new SortProfile(new[] { new SortRule(RuleKind.ModName), script });
        var rows = new[] { Tool("A", 1, 2), Tool("A", 10, 2), Tool("A", 2, 1), Tool("B", 1, 2) };
        var page = OutlinePage.Build(rows, profile, 4);
        Assert.IsFalse(page.Strokes.Any(s => s.Cell == 0 && s.Edge == GroupEdges.Right), "Same mod, same tool quality, different strength.");
        Assert.AreEqual(1, page.Strokes.Single(s => s.Cell == 1 && s.Edge == GroupEdges.Right).Depth, "Only the visual band changes here.");
        Assert.IsTrue(page.Strokes.Any(s => s.Cell == 2 && s.Edge == GroupEdges.Right && s.Depth == 0 && !s.Inset), "Mod changes even if display name is identical.");
    }

    [TestMethod]
    public void VisualStageOutlinesSlotsInsteadOfEquipmentFamiliesAcrossRows()
    {
        ItemInfo Gear(string id, string slot, string? shape) => new ItemInfo(id, null, "m", false, null, slot).WithIcon(null, 1, shape);
        var profile = new SortProfile(new[] { SortRule.VisualSimilarity("function score(distance) {return 0;}") });
        var rows = new[] { Gear("other-slot", "back", "tall:lower"), Gear("wide", "head", "wide:upper"),
            Gear("tall", " HEAD ", "tall:lower"), Gear("no-icon", "head", null) };
        var sorted = RuleSorter.Sort(rows, profile).ToArray();
        CollectionAssert.AreEqual(new[] { "other-slot", "no-icon", "tall", "wide" }, sorted.Select(i => i.Id).ToArray(),
            "The visual family still controls sort order within the slot.");

        var page = OutlinePage.Build(sorted, profile, 2);
        Assert.IsTrue(page.Strokes.Any(s => s.Cell == 0 && s.Edge == GroupEdges.Right), "Different slots still have a border.");
        Assert.IsFalse(page.Strokes.Any(s => s.Cell == 1 && s.Edge == GroupEdges.Bottom), "Same-slot families connect vertically.");
        Assert.IsFalse(page.Strokes.Any(s => s.Cell == 2 && s.Edge == GroupEdges.Right), "Same-slot families connect horizontally.");
        Assert.AreEqual(1, page.Strokes.Where(s => s.Cell != 0).Select(s => s.Color).Distinct().Count(),
            "All equipment in the head slot shares a single outline, including equipment without an icon family.");
    }

    [TestMethod]
    public void VisualSlotOutlinesRespectModBoundaries()
    {
        ItemInfo Gear(string mod, string slot, string shape) =>
            new ItemInfo(shape, null, "Shared", false, null, slot, modId: mod).WithIcon(null, 1, shape);
        var profile = new SortProfile(new[] { new SortRule(RuleKind.ModName),
            SortRule.VisualSimilarity("function score(distance) {return 0;}") });
        var rows = new[] { Gear("m", "head", "wide:upper"), Gear("n", "head", "wide:upper"),
            Gear("m", "back", "tall:lower"), Gear("m", "head", "tall:lower") };
        var page = OutlinePage.Build(RuleSorter.Sort(rows, profile).ToArray(), profile, 4);

        Assert.AreEqual(1, page.Strokes.Single(s => s.Cell == 0 && s.Edge == GroupEdges.Right).Depth,
            "Different slots within a mod keep their divider.");
        Assert.IsFalse(page.Strokes.Any(s => s.Cell == 1 && s.Edge == GroupEdges.Right),
            "Different families in the same slot and mod share an outline.");
        Assert.IsTrue(page.Strokes.Any(s => s.Cell == 2 && s.Edge == GroupEdges.Right && s.Depth == 0),
            "The outer mod border remains even where the slot matches.");
    }

    [TestMethod]
    public void UnsplitIntermediateStagesDoNotChangeDescendantColorsAcrossViews()
    {
        var rows = new[] { Row("a", "M", "tool"), Row("b", "M", "tool"), Row("c", "M", "food"), Row("d", "N", "food") };
        var profile = new SortProfile(new[] { new SortRule(RuleKind.ModName), new SortRule(RuleKind.Category), new SortRule(RuleKind.Id) });
        var catalog = OutlinePage.Build(rows, profile, 4);
        var preview = OutlinePage.Build(rows.Take(2).ToArray(), profile, 2);
        Assert.AreEqual(catalog.Strokes.Single(s => s.Cell == 0 && s.Edge == GroupEdges.Right).Color,
            preview.Strokes.Single(s => s.Cell == 0 && s.Edge == GroupEdges.Right).Color);
        Assert.IsTrue(preview.Strokes.All(s => s.Depth is 0 or 2));
    }
}
