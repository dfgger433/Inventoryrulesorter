using System;
using System.IO;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace SorterTests;

[TestClass]
public class VisualSimilarityTests
{
    private static string Candidate => Path.Combine(AppContext.BaseDirectory, "rules", "visual-similarity.json");
    private static ItemInfo Item(string id, string category, int count = 1) =>
        new(id, null, null, true, category, null, count: count);

    [TestMethod]
    public void ShippedRulePlacesSimilarIconsTogetherAcrossUnrelatedIds()
    {
        var a = Item("01", "custom").WithIcon("canvas_pack", .78);
        var b = Item("02", "custom").WithIcon("long_rod", 4);
        var c = Item("03", "custom").WithIcon("field_pack", .82);
        var d = Item("04", "custom").WithIcon("steel_rod", 4.1);
        var profile = InventorySortApi.LoadRuleDirectory(Path.Combine(AppContext.BaseDirectory, "rules"));
        var input = new[] { a, b, c, d };
        var sorted = RuleSorter.Sort(input, profile).ToArray();
        Assert.AreEqual(1, Math.Abs(Array.IndexOf(sorted, a) - Array.IndexOf(sorted, c)));
        Assert.AreEqual(1, Math.Abs(Array.IndexOf(sorted, b) - Array.IndexOf(sorted, d)));
        CollectionAssert.AreEqual(sorted, RuleSorter.Sort(input.Reverse(), profile).ToArray());
    }

    [TestMethod]
    public void ShippedRulesGroupBySourceBeforeVisualClassification()
    {
        var vanilla = Item("base-item", "custom");
        var aOther = new ItemInfo("addon-a-other", null, "Addon A", false, "custom", null, modId: "addon.a");
        var aHat = new ItemInfo("addon-a-hat", null, "Addon A", false, "custom", "hat", modId: "addon.a");
        var bHat = new ItemInfo("addon-b-hat", null, "Addon B", false, "custom", "hat", modId: "addon.b");
        var profile = InventorySortApi.LoadRuleDirectory(Path.Combine(AppContext.BaseDirectory, "rules"));

        var sorted = RuleSorter.Sort(new[] { bHat, aOther, aHat, vanilla }, profile).ToArray();

        CollectionAssert.AreEqual(new[] { vanilla, aHat, aOther, bHat }, sorted);
    }

    [TestMethod]
    public void SmallGroupMinimizesActualScriptCost()
    {
        var input = new[] { 1, 15, 3, 40, 5, 10 }.Select((count, i) => Item(i.ToString(), "", count)).ToArray();
        var profile = new SortProfile(new[] { SortRule.VisualSimilarity("return distance('Count');") });
        var sorted = RuleSorter.Sort(input, profile).ToArray();
        double Edge(ItemInfo a, ItemInfo b) => new ItemFeatureDistance(a).Difference(new ItemFeatureDistance(b), "Count");
        double Oracle(ItemInfo last, ItemInfo[] rest) => rest.Length == 0 ? 0 :
            rest.Min(next => Edge(last, next) + Oracle(next, rest.Where(i => i != next).ToArray()));
        double best = input.Min(first => Oracle(first, input.Where(i => i != first).ToArray()));
        Assert.AreEqual(best, sorted.Zip(sorted.Skip(1), Edge).Sum(), 1e-10);
    }

    [TestMethod]
    public void PrefixesRemainSeparateAndEqualFeaturesPassToLaterRules()
    {
        var input = new[] { Item("a", "B", 1), Item("a", "A", 9), Item("b", "A", 5),
            Item("a", "A", 2), Item("c", "B", 3) };
        var profile = new SortProfile(new[] { new SortRule(RuleKind.Category),
            SortRule.VisualSimilarity("return distance('Id');"), new SortRule(RuleKind.Count) });
        var sorted = RuleSorter.Sort(input, profile).ToArray();
        CollectionAssert.AreEqual(new[] { "A", "A", "A", "B", "B" }, sorted.Select(x => x.Category).ToArray());
        Assert.AreEqual(Array.IndexOf(sorted, input[3]) + 1, Array.IndexOf(sorted, input[1]));
        var flat = new SortProfile(new[] { SortRule.VisualSimilarity("return 0;") });
        CollectionAssert.AreEqual(input, RuleSorter.Sort(input, flat).ToArray());
    }

    [TestMethod]
    public void LargeGroupIsStableInBothDirectionsAndProjectsOnce()
    {
        var input = Enumerable.Range(0, 72).Select(i => Item(i.ToString(), "family" + (i % 3))).ToArray();
        var script = "return 100 * distance('Category') + distance('Id');";
        SortProfile Profile(bool descending) => new(new[] { SortRule.VisualSimilarity(script, descending) });
        int projections = 0;
        var sorted = RuleSorter.Sort(input, i => { projections++; return i; }, Profile(false)).ToArray();
        Assert.AreEqual(input.Length, projections);
        Assert.AreEqual(2, sorted.Zip(sorted.Skip(1), (a, b) => a.Category != b.Category).Count(changed => changed));
        var reversed = sorted.Reverse().ToArray();
        CollectionAssert.AreEqual(reversed, RuleSorter.Sort(reversed, Profile(true)).ToArray());
        CollectionAssert.AreEqual(sorted, RuleSorter.Sort(reversed, Profile(false)).ToArray());
    }

    [TestMethod]
    public void CandidateKeepsItsReferenceAndOnlyAnEditedTagWritesScriptText()
    {
        var rule = InventorySortApi.LoadRuleFile(Candidate).WithDirection(true);
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "visual-rule-" + Guid.NewGuid().ToString("N")));
        string active = Path.Combine(directory.FullName, "rules");
        try
        {
            ProfileStore.Save(active, new SortProfile(new[] { rule }));
            string path = Path.Combine(active, "visual-similarity.json");
            var doc = JObject.Parse(File.ReadAllText(path));
            Assert.AreEqual(BuiltInTags.VisualPath, (string?)doc["customTag"]);
            Assert.IsNull(doc["scriptFile"]);
            Assert.IsNull(doc["script"]);
            Assert.AreEqual(0, directory.GetFiles("*.js", SearchOption.AllDirectories).Length);
            Assert.AreEqual(rule.Script, ProfileStore.Load(active).Rules.Single().Script);
            var tag = CustomTag.Visual(BuiltInTags.Visual, "function score(distance) { return distance('Name'); }");
            ProfileStore.Save(active, new SortProfile([rule], [tag]));
            Assert.IsTrue(JToken.DeepEquals(doc, JObject.Parse(File.ReadAllText(path))));
            var savedTag = JObject.Parse(File.ReadAllText(Path.Combine(active, "tags", tag.Name + ".json")));
            Assert.AreEqual("VisualSimilarity", (string?)savedTag["kind"]);
            var file = directory.GetFiles("*.js", SearchOption.AllDirectories).Single();
            Assert.AreEqual(Path.GetFullPath(Path.Combine(directory.FullName, (string)savedTag["scriptFile"]!)), file.FullName);
            Assert.AreEqual(tag.VisualScript, File.ReadAllText(file.FullName));
            const string edited = "function score(distance) { return distance('Count'); }";
            File.WriteAllText(file.FullName, edited);
            var loaded = ProfileStore.Load(active).Rules.Single();
            Assert.IsTrue(loaded.Descending);
            Assert.AreEqual(edited, loaded.Script);
            var standalone = InventorySortApi.LoadRuleFile(path);
            Assert.AreEqual(edited, standalone.Script);
            Assert.AreNotEqual(edited, rule.Script);
            ProfileStore.Save(active, new SortProfile([standalone]));
            Assert.AreEqual(edited, ProfileStore.Load(active).Rules.Single().Script);
            ProfileStore.Save(active, new SortProfile([standalone], BuiltInTags.Definitions));
            Assert.AreEqual(rule.Script, ProfileStore.LoadWithDefaults(active).Rules.Single().Script);
            Assert.AreEqual(edited, File.ReadAllText(file.FullName));
            Assert.IsFalse(File.Exists(Path.Combine(active, "tags", tag.Name + ".json")));
        }
        finally { directory.Delete(true); }
    }
}
