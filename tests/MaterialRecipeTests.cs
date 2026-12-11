extern alias GameAssembly;

using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NativeSlot = GameAssembly::RecipeItem;
using NativeResult = GameAssembly::RecipeResult;
using NativeCategory = GameAssembly::Recipes.RecipeCategory;

namespace SorterTests;

[TestClass]
public sealed class MaterialRecipeTests
{
    [TestMethod]
    public void CombinesMultipleBranchesAndNormalizesBatchYield()
    {
        var index = new MaterialRecipeIndex(["ore", "wood", "plate"],
        [
            new("plate", 2, [["ore"], ["ore"], ["ore"]]),
            new("fastener", 2, [["ore"]]),
            new("device", 1, [["plate"], ["fastener"], ["fastener"], ["wood"]]),
            new("device", 1, [["ore"]]),
            new("upgrade", 1, [["device"], ["plate"]]),
            new("tie", 1, [["wood"], ["ore"]])
        ]);
        Assert.IsTrue(index.Find("ore")!.Value.IsRoot);
        Assert.IsFalse(index.Find("plate")!.Value.IsRoot);
        Assert.AreEqual(1.5, index.Find("plate")!.Value.Weight);
        Assert.AreEqual(2.5, index.Find("device")!.Value.Weight);
        Assert.AreEqual(4d, index.Find("upgrade")!.Value.Weight);
        Assert.AreEqual("ore", index.Find("tie")!.Value.Root);
        Assert.IsNull(index.Find("unrelated"));
    }

    [TestMethod]
    public void KeepsWeakerAncestryForDownstreamAndDoesNotCountQualityAlternativesTwice()
    {
        var index = new MaterialRecipeIndex(["metal", "wood"],
        [
            new("a", 1, [["metal"], ["metal"], ["wood"]]),
            new("b", 1, [["metal"], ["wood"]]),
            new("end", 1, [["a", "b"], ["wood"], ["wood"]])
        ]);
        Assert.AreEqual("metal", index.Find("a")!.Value.Root);
        Assert.AreEqual("wood", index.Find("end")!.Value.Root);
        Assert.AreEqual(3d, index.Find("end")!.Value.Weight);
    }

    [TestMethod]
    public void StopsCyclesForEachRootAndKeepsDownstreamProducts()
    {
        var index = new MaterialRecipeIndex(["ore", "wood", "cycle1", "cycle2"],
        [
            new("a", 1, [["b"], ["b"]]),
            new("a", 1, [["ore"]]),
            new("b", 1, [["a"], ["a"]]),
            new("b", 1, [["wood"]]),
            new("c", 1, [["b"], ["a"]]),
            new("cycle1", 1, [["cycle2"]]),
            new("cycle2", 1, [["cycle1"]])
        ]);
        Assert.AreEqual("wood", index.Find("a")!.Value.Root);
        Assert.AreEqual(2d, index.Find("a")!.Value.Weight);
        Assert.AreEqual("ore", index.Find("b")!.Value.Root);
        Assert.AreEqual(2d, index.Find("b")!.Value.Weight);
        Assert.AreEqual(3d, index.Find("c")!.Value.Weight);
        Assert.IsNull(index.Find("cycle1"));
        Assert.IsNull(index.Find("cycle2"));
    }

    [TestMethod]
    public void GameProjectionMatchesQualityAndExcludesToolsLiquidsAndRepairs()
    {
        var index = GameMaterialRecipes.Build(
        [
            ("unused", null, " material ", null),
            ("good", null, null, [new CraftingQuality("fiber", 3), new CraftingQuality("fiber", 2)]),
            ("weak", null, null, [new CraftingQuality("fiber", 1)]),
            ("ignored", null, null, [new CraftingQuality("fiber", 3)]),
        ],
        [
            new Recipe { result = new NativeResult { id = "fabric", amount = 2 }, items =
            [
                new NativeSlot { quality = new CraftingQuality("fiber", 2), ignoredId = "ignored", destroyItem = true },
                new NativeSlot { specific = true, specificId = "good", destroyItem = true },
                new NativeSlot { specific = true, specificId = "tool", destroyItem = false },
                new NativeSlot { specific = true, specificId = "liquid", isLiquid = true, destroyItem = true },
            ] },
            new Recipe { isRepair = true, result = new NativeResult { id = "good", amount = 1 }, items =
                [new NativeSlot { specific = true, specificId = "repair", destroyItem = true }] },
            new Recipe { result = new NativeResult { id = "drink", amount = 1, isLiquid = true }, items =
                [new NativeSlot { specific = true, specificId = "fruit", destroyItem = true }] },
        ]);
        Assert.IsTrue(index.Find("unused")!.Value.IsRoot);
        Assert.IsTrue(index.Find("good")!.Value.IsRoot);
        Assert.AreEqual("good", index.Find("fabric")!.Value.Root);
        Assert.AreEqual(1d, index.Find("fabric")!.Value.Weight);
        foreach (string id in new[] { "weak", "ignored", "tool", "liquid", "repair", "drink", "fruit" })
            Assert.IsNull(index.Find(id), id);
    }

    [TestMethod]
    public void VanillaStyleFamiliesFollowBothDirectionsAndStopAtTheWoodScrapsAnchor()
    {
        static NativeSlot Input(string id) => new() { specific = true, specificId = id };
        static NativeSlot Fiber() => new() { quality = new CraftingQuality("foliage") };
        static Recipe Produces(string id, params NativeSlot[] slots) =>
            new() { result = new NativeResult { id = id, amount = 1 }, items = slots.ToList(), category = NativeCategory.Utilities };

        var index = GameMaterialRecipes.Build(
        [
            ("foliage", null, "material", [new CraftingQuality("foliage")]),
            ("dryfoliage", null, null, [new CraftingQuality("foliage")]),
            ("woodscraps", null, "material", [new CraftingQuality("flammable")]),
            ("woodcube", null, "material", [new CraftingQuality("flammable")]),
            ("canvas", null, "material", null),
            ("rope", null, "material", null),
            ("string", null, "material", null),
            ("woodpanel", null, "material", null),
            ("stick", null, "material", null),
            ("other_fuel", null, "material", [new CraftingQuality("flammable")]),
        ],
        [
            Produces("funguschunk", Input("fungusbase")),
            Produces("fungusbase", Input("funguschunk")), // Upstream cycle.
            Produces("foliage", Input("funguschunk")),
            Produces("canvas", Fiber(), Input("other_fuel")),
            Produces("rope", Fiber()),
            Produces("string", Input("rope")),
            Produces("woodscraps", Fiber()),
            Produces("woodcube", Input("woodscraps")),
            Produces("woodpanel", Input("woodcube")),
            Produces("stick", Input("woodcube")),
            Produces("campfire", new NativeSlot { quality = new CraftingQuality("flammable") }),
            Produces("food", Input("funguschunk")),
        ]);
        AssertMember("fungusbase", "foliage", -2);
        AssertMember("funguschunk", "foliage", -1);
        AssertMember("dryfoliage", "foliage", 0);
        AssertMember("foliage", "foliage", 0);
        AssertMember("canvas", "foliage", 1);
        AssertMember("rope", "foliage", 1);
        AssertMember("string", "foliage", 2);
        AssertMember("woodscraps", "woodscraps", 0);
        AssertMember("woodcube", "woodscraps", 1);
        AssertMember("woodpanel", "woodscraps", 2);
        AssertMember("stick", "woodscraps", 2);
        AssertMember("other_fuel", "other_fuel", 0);
        AssertMember("campfire", "other_fuel", 0);
        Assert.IsNull(index.Find("food"));

        var materialRule = new SortRule(RuleKind.MaterialRecipe, descending: true);
        var profile = new SortProfile([materialRule, new SortRule(RuleKind.Id)]);
        string[] chain = ["fungusbase", "funguschunk", "foliage", "canvas", "rope", "string", "woodscraps", "woodcube", "stick", "woodpanel"];
        var input = chain.Reverse().Select(id => Snapshot(id, index.Find(id)!.Value));
        CollectionAssert.AreEqual(chain, RuleSorter.Sort(input, profile).Select(item => item.Id).ToArray());
        Assert.AreEqual(OutlinePage.Value(Snapshot("funguschunk", index.Find("funguschunk")!.Value), materialRule, profile),
            OutlinePage.Value(Snapshot("rope", index.Find("rope")!.Value), materialRule, profile));

        void AssertMember(string id, string family, int steps)
        {
            Assert.IsTrue(index.Find(id).HasValue, id);
            var member = index.Find(id)!.Value;
            Assert.AreEqual(family, member.Root, id);
            Assert.AreEqual(steps, member.RecipeSteps, id);
        }
    }

    [TestMethod]
    public void MaterialRecipeRuleSortsByRootAndWeightAndOutlinesByRootOnly()
    {
        var rule = new SortRule(RuleKind.MaterialRecipe, descending: true);
        var profile = new SortProfile([rule]);
        var root = Snapshot("ore", new("ore", 1, true));
        var light = Snapshot("light", new("ore", 0.5, false));
        var heavy = Snapshot("heavy", new("ore", 3, false)).WithRuntimeState(ammoRounds: 2);
        var wood = Snapshot("wood", new("wood", 1, true));
        var ungrouped = new ItemInfo("unrelated", "unrelated", null, true, null, null);
        ItemInfo[] input = [ungrouped, light, wood, heavy, root];
        CollectionAssert.AreEqual(new[] { "ore", "heavy", "light", "wood", "unrelated" },
            RuleSorter.Sort(input, profile).Select(item => item.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "ore", "light", "heavy", "wood", "unrelated" },
            RuleSorter.Sort(input, new SortProfile([rule.WithDirection(false)])).Select(item => item.Id).ToArray());
        Assert.AreEqual(OutlinePage.Value(root, rule, profile), OutlinePage.Value(heavy, rule, profile));
        Assert.AreNotEqual(OutlinePage.Value(wood, rule, profile), OutlinePage.Value(heavy, rule, profile));
    }

    private static ItemInfo Snapshot(string id, MaterialFamily family) =>
        new ItemInfo(id, id, null, true, null, null).WithMaterialFamily(family);
}
