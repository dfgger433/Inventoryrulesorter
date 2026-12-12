using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryRuleSorter.Tests;

[TestClass]
public class VanillaVisualGroupTests
{
    private static SortRule Visual => InventorySortApi.LoadRuleFile(
        Path.Combine(AppContext.BaseDirectory, "rules", "visual-similarity.json"));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PurposeGroupsUnitePreviouslySeparateBandsAfterExistingFamilies(bool descending)
    {
        var rule = Visual.WithDirection(descending);
        var profile = new SortProfile([rule]);
        var torn = new ItemInfo("rippeddressing", "Torn", null, true, "medical", null)
            .WithMaterialFamily(null, tier: (true, 1));
        var bandage = new ItemInfo("bandage", "绷带", null, true, "medical", null);
        var bag = new ItemInfo("pouch", null, null, true, "container", null);
        var family = new ItemInfo("cereal", null, null, true, "food", null)
            .WithMaterialFamily(null, tier: (true, 1), dependencyGroup: "grain");
        var tool = new ItemInfo("torch", null, null, true, "tool", null);
        var equipment = new ItemInfo("purse", null, null, true, "container", "belt");
        var unknown = new ItemInfo("unknown", null, null, true, "medical", null);
        var material = new ItemInfo("unknown-material", null, null, true, null, null, tags: ["material"]);

        ItemInfo[] input = [unknown, torn, family, tool, bag, material, equipment, bandage];
        var sorted = RuleSorter.Sort(input, profile);
        CollectionAssert.AreEqual(new[] { "equipment:belt", "tool:none", "material:group:grain", "vanilla:02:bags",
            "vanilla:13:dressings", "vanilla:13:dressings", "material", "other" },
            sorted.Select(item => OutlinePage.Value(item, rule, profile)).ToArray());
    }

    [TestMethod]
    public void MatchingIdsDoNotOptModsOrCustomClassifiersIntoPurposeGroups()
    {
        var rule = Visual;
        var profile = new SortProfile([rule]);
        var addon = new ItemInfo("bandage", null, "Addon", false, "medical", null);
        var addonMaterial = new ItemInfo("rippeddressing", null, "Addon", false, "medical", null, tags: ["material"]);
        Assert.AreEqual("other", OutlinePage.Value(addon, rule, profile));
        Assert.AreEqual("material", OutlinePage.Value(addonMaterial, rule, profile));

        var vanilla = new ItemInfo("bandage", null, null, true, "medical", null);
        var custom = SortRule.VisualSimilarity("function classifyItem(item, context) { return 'other'; } function score(distance) { return 0; }");
        Assert.AreEqual("other", OutlinePage.Value(vanilla, custom, new SortProfile([custom])));
    }
}
