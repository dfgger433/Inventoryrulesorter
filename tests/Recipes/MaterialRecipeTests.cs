extern alias GameAssembly;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NativeRecipes = GameAssembly::Recipes;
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
        Assert.AreEqual((true, (int?)1), index.FindTier("fabric"));
        Assert.AreEqual((true, (int?)0), index.FindTier("fruit")); // Solid input even though the output is a liquid.
        foreach (string id in new[] { "weak", "ignored", "tool", "liquid", "repair", "drink" })
            Assert.IsFalse(index.FindTier(id).IsMaterial, id);
    }

    [TestMethod]
    public void TierIndexUsesCheapestFullRouteAndDoesNotBootstrapCycles()
    {
        var index = new MaterialRecipeIndex(["ore", "wood", "unused"],
        [
            new("plate", 1, [["ore"], ["ore"]]),
            new("sheet", 1, [["plate"]]),
            new("mix", 1, [["wood"], ["ore"]]),
            new("advanced", 1, [["sheet"], ["wood"]]),
            new("alternate", 1, [["wood"], ["ore"]]),
            new("alternate", 1, [["ore"]]),
            new("quality", 1, [["plate", "ore"], ["ore", "wood"]]),
            new("downstream", 1, [["cycle-a", "alternate"]]),
            new("cycle-a", 1, [["cycle-b"]]),
            new("cycle-b", 1, [["cycle-a"]]),
            new("unknown", 1, [["ore"], []]),
            new("tool-only-recipe", 1, []),
        ]);

        AssertLevel(0, "ore", "wood", "unused");
        AssertLevel(1, "plate", "alternate", "quality");
        AssertLevel(2, "sheet", "mix", "downstream", "tool-only-recipe");
        AssertLevel(3, "advanced");
        AssertLevel(null, "unknown", "cycle-a", "cycle-b");
        Assert.IsFalse(index.FindTier("unrelated").IsMaterial);

        void AssertLevel(int? level, params string[] ids)
        {
            foreach (string id in ids) Assert.AreEqual((true, level), index.FindTier(id), id);
        }
    }

    [TestMethod]
    public void TierIndexCountsDepletingMaterialQualitiesButNotReusableTools()
    {
        var index = GameMaterialRecipes.Build(
        [
            ("nails", null, "material", [new CraftingQuality("nails", 1)]),
            ("hammer", "tool", null, [new CraftingQuality("hammering", 2)]),
        ],
        [
            new Recipe { result = new NativeResult { id = "assembly", amount = 1 }, category = NativeCategory.Materials, items =
            [
                new NativeSlot { specific = true, specificId = "wood" },
                new NativeSlot { quality = new CraftingQuality("nails", 0.5f), destroyItem = false },
                new NativeSlot { quality = new CraftingQuality("hammering", 1), destroyItem = false },
            ] },
        ]);
        Assert.AreEqual((true, (int?)2), index.FindTier("assembly"));
        Assert.AreEqual((true, (int?)0), index.FindTier("nails"));
        Assert.IsFalse(index.FindTier("hammer").IsMaterial);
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
    public void FirstTierRequiresOneRawMaterialAcrossSlotsAndAlternatives()
    {
        var index = new MaterialRecipeIndex(["ore", "wood", "fiber-a", "fiber-b"],
        [
            new("plate", 1, [["ore"], ["ore"]]),
            new("mixed", 1, [["ore"], ["wood"]]),
            new("alternate", 1, [["ore"]]),
            new("alternate", 1, [["wood"]]),
            new("sheet", 1, [["plate"]]),
            new("unknown", 1, [["ore"], []]),
            new("cloth", 1, [["fiber-a", "fiber-b"], ["fiber-a", "fiber-b"]]),
            new("opaque", 1, [["ore", "wood"]]),
            new("cycle-a", 1, [["cycle-b"]]),
            new("cycle-b", 1, [["cycle-a"]]),
            new("fixture", 1, [["ore"]], materialOutput: false),
        ], new Dictionary<string, string[]> { ["fiber"] = ["fiber-a", "fiber-b"] });

        Assert.AreEqual("ore", index.FindFirstTier("plate")?.Root);
        Assert.IsTrue(index.FindFirstTier("ore")?.IsRoot);
        foreach (string id in new[] { "cloth", "fiber-a", "fiber-b" })
            Assert.AreEqual("fiber", index.FindFirstTier(id)?.Root, id);
        foreach (string id in new[] { "wood", "mixed", "alternate", "sheet", "unknown", "opaque", "cycle-a", "cycle-b", "fixture" })
            Assert.IsNull(index.FindFirstTier(id), id);
    }

    [TestMethod]
    public void StockVisualRuleSortsAndOutlinesVanillaMaterialFamilies()
    {
        var previous = NativeRecipes.recipes;
        try
        {
            NativeRecipes.SetUpRecipes();
            static CraftingQuality[] Quality(string id) => [new(id)];
            (string Id, string? Category, string? Tags, IEnumerable<CraftingQuality>? Qualities)[] definitions =
            [
                ("foliage", null, "material", Quality("foliage")), ("dryfoliage", null, "material", Quality("foliage")),
                ("woodscraps", null, "material", Quality("flammable")), ("woodcube", null, "material", Quality("flammable")),
                ("canvas", null, "material", null), ("rope", null, "material", null), ("string", null, "material", null),
                ("woodpanel", null, "material", null), ("stick", null, "material", null), ("firestarter", null, "material", null),
                ("probesubstance", null, "material", null),
            ];
            var index = GameMaterialRecipes.Build(definitions, NativeRecipes.recipes);
            var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
            var rule = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
            var input = definitions.Reverse().Select(entry => new ItemInfo(entry.Item1, entry.Item1, null, true, null, null, tags: ["material"])
                .WithMaterialFamily(index.Find(entry.Item1), index.FindFirstTier(entry.Item1), index.FindTier(entry.Item1),
                    index.FindDependencyGroup(entry.Item1))
                .WithRuntimeState()).ToArray();
            var ordered = RuleSorter.Sort(input, profile);

            // A raw material with no recipe dependency and a cross-family composite are not given a family.
            Assert.IsNull(index.FindDependencyGroup("probesubstance"));
            Assert.IsNull(index.FindDependencyGroup("firestarter"));
            Assert.AreEqual("firestarter", ordered.First().Id);
            Assert.AreEqual("probesubstance", ordered.Last().Id);
            foreach (var item in ordered)
            {
                string? group = index.FindDependencyGroup(item.Id);
                string expected = group != null ? "material:group:" + group :
                    item.Id == "firestarter" ? "vanilla:24:fire" : "material";
                Assert.AreEqual(expected, OutlinePage.Value(item, rule, profile), item.Id);
            }

            // Members of one dependency family are contiguous and ordered by recipe tier,
            // even when unrelated families share a tier.
            foreach (var family in ordered.Where(item => index.FindDependencyGroup(item.Id) != null)
                         .GroupBy(item => index.FindDependencyGroup(item.Id)!))
            {
                var tiers = family.Select(item => item.MaterialTier!.Value).ToArray();
                CollectionAssert.AreEqual(tiers.OrderBy(tier => tier).ToArray(), tiers, family.Key);
            }
            CollectionAssert.AreEquivalent(new[] { "woodscraps", "woodcube", "woodpanel", "stick" },
                ordered.Where(item => index.FindDependencyGroup(item.Id) == "woodscraps").Select(item => item.Id).ToArray());
            CollectionAssert.AreEquivalent(new[] { "foliage", "dryfoliage", "canvas", "rope", "string" },
                ordered.Where(item => index.FindDependencyGroup(item.Id) == "foliage").Select(item => item.Id).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 1, 1, 1, 2, 1, 2, 3, 3 },
                ordered.Skip(1).Take(9).Select(item => item.MaterialTier!.Value).ToArray());

            var custom = new SortProfile([SortRule.VisualSimilarity("function score(distance) { return 0; }")]);
            Assert.AreEqual("other", OutlinePage.Value(ordered[0], custom.Rules[0], custom));
        }
        finally { NativeRecipes.recipes = previous; }
    }

    [TestMethod]
    public void StockVisualRuleKeepsToolsSeparateAndOrdersMultiDigitTiersWithinOneFamily()
    {
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        var rule = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
        ItemInfo AtTier(string id, int? tier, string? group, string? category = null, string[]? tags = null) =>
            new ItemInfo(id, id, null, true, category, null, tags: tags)
                .WithMaterialFamily(null, tier: (true, tier), dependencyGroup: group);
        var hat = new ItemInfo("hat", "hat", null, true, null, "hat");
        var other = new ItemInfo("otheritem", "otheritem", null, true, null, null);
        ItemInfo[] input = [other, AtTier("ten", 10, "ore"), AtTier("ungrouped", null, null),
            AtTier("two", 2, "ore"), AtTier("hammer", 0, null, "tool"), hat,
            AtTier("raw", 0, "ore"), AtTier("wood", 1, "wood")];

        var ordered = RuleSorter.Sort(input, profile);
        CollectionAssert.AreEqual(new[] { "hat", "hammer", "raw", "two", "ten", "wood", "ungrouped", "otheritem" },
            ordered.Select(item => item.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "equipment:hat", "tool:none", "material:group:ore", "material:group:ore",
            "material:group:ore", "material:group:wood", "material", "other" },
            ordered.Select(item => OutlinePage.Value(item, rule, profile)).ToArray());
    }

    [TestMethod]
    public void UnrelatedRecipeChainsKeepSeparateGroupsAtEqualTiers()
    {
        var index = new MaterialRecipeIndex(["a0", "b0"],
        [
            new("a1", 1, [["a0"]]),
            new("a2", 1, [["a1"]]),
            new("b1", 1, [["b0"]]),
        ]);
        Assert.AreEqual("a0", index.FindDependencyGroup("a1"));
        Assert.AreEqual("a0", index.FindDependencyGroup("a2"));
        Assert.AreEqual("b0", index.FindDependencyGroup("b1"));
        Assert.AreEqual((true, (int?)1), index.FindTier("a1"));
        Assert.AreEqual((true, (int?)1), index.FindTier("b1"));

        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        var rule = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
        ItemInfo Snapshot(string id) => new ItemInfo(id, id, null, true, null, null, tags: ["material"])
            .WithMaterialFamily(index.Find(id), index.FindFirstTier(id), index.FindTier(id), index.FindDependencyGroup(id));
        var ordered = RuleSorter.Sort([Snapshot("b1"), Snapshot("a2"), Snapshot("a1"), Snapshot("a0")], profile);
        Assert.AreEqual("material:group:a0", OutlinePage.Value(ordered[0], rule, profile));
        // One family shares one outline even across tiers, while the unrelated family stays apart.
        Assert.AreEqual(OutlinePage.Value(ordered[0], rule, profile),
            OutlinePage.Value(ordered.Single(item => item.Id == "a2"), rule, profile));
        Assert.AreNotEqual(OutlinePage.Value(ordered[0], rule, profile),
            OutlinePage.Value(ordered.Single(item => item.Id == "b1"), rule, profile));
        Assert.AreEqual("a0", ordered[0].MaterialDependencyGroup);
        Assert.AreEqual("b0", ordered[^1].MaterialDependencyGroup);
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

    [TestMethod]
    public void CompositeMaterialRecipesNeverBridgeUnrelatedVanillaFamilies()
    {
        var previous = NativeRecipes.recipes;
        try
        {
            NativeRecipes.SetUpRecipes();
            static CraftingQuality[] Quality(string id) => [new(id)];
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var recipe in NativeRecipes.recipes)
            {
                if (recipe == null || recipe.isRepair || recipe.result == null) continue;
                if (!recipe.result.isLiquid && !string.IsNullOrWhiteSpace(recipe.result.id)) ids.Add(recipe.result.id);
                if (recipe.items == null) continue;
                foreach (var slot in recipe.items)
                    if (slot != null && !slot.isLiquid && slot.specific && !string.IsNullOrWhiteSpace(slot.specificId))
                        ids.Add(slot.specificId);
            }
            var definitions = ids.OrderBy(id => id, StringComparer.Ordinal).Select(id => (
                Id: id,
                Category: (string?)null,
                Tags: (string?)(id is "foliage" or "dryfoliage" or "woodscraps" or "woodcube" or "nails" or "firestarter"
                    ? "material" : null),
                Qualities: (IEnumerable<CraftingQuality>?)(id is "foliage" or "dryfoliage" ? Quality("foliage")
                    : id is "woodscraps" or "woodcube" ? Quality("flammable")
                    : id == "nails" ? Quality("nails") : null))).ToArray();

            var index = GameMaterialRecipes.Build(definitions, NativeRecipes.recipes);

            AssertGroup(index, "foliage", "funguschunk", "foliage", "rope", "string", "canvas");
            AssertGroup(index, "woodscraps", "woodscraps", "woodcube", "woodpanel", "stick");
            AssertGroup(index, "scrapmetal", "scrapmetal", "scrapcube", "scrappanel", "scraptube", "nails");
            Assert.IsNull(index.FindDependencyGroup("casing"));
            Assert.AreEqual((true, (int?)3), index.FindTier("casing"));
            var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
            var visual = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
            var casing = index.Apply(new ItemInfo("casing", "casing", null, true, "custom", null, tags: ["bullet"]));
            Assert.AreEqual("vanilla:07:ammo", OutlinePage.Value(casing, visual, profile));
            AssertGroup(index, "ilmenitechunk", "ilmenitechunk", "titaniumslab", "titaniumsheet", "titaniumrod");
            AssertGroup(index, "plasticchunk", "plasticchunk", "flexiglass");
            AssertGroup(index, "rawcopper", "rawcopper", "processedcopper", "bundleofwires", "circuitboard", "lcdscreen");
            var batteries = new[] { "smallbattery", "mediumbattery", "largebattery" };
            foreach (string id in batteries)
            {
                Assert.IsNull(index.FindDependencyGroup(id), id);
                Assert.IsFalse(Snapshot(id).IsRecipeMaterial, id);
                Assert.AreEqual("vanilla:34:batteries", OutlinePage.Value(Snapshot(id), visual, profile), id);
            }
            var mixed = new[] { "circuitboard", "largebattery", "mediumbattery", "smallbattery" }.Select(Snapshot);
            CollectionAssert.AreEqual(batteries.Append("circuitboard").ToArray(),
                RuleSorter.Sort(mixed, profile).Select(item => item.Id).ToArray());
            Assert.AreEqual((true, (int?)2), index.FindTier("bundleofwires"));
            Assert.IsTrue(index.Apply(new ItemInfo("plasticchunk", null, null, true, null, null)).RecipeConsumers.Contains("bundleofwires"));
            AssertGroup(index, "stonefruitopen", "stonefruitopen", "flammablepowder");
            AssertGroup(index, "carcass", "carcass", "largecarcass");

            foreach (string composite in new[] { "magazinebase", "autoinjector", "firestarter" })
                Assert.IsNull(index.FindDependencyGroup(composite), composite);

            ItemInfo Snapshot(string id) => index.Apply(new ItemInfo(id, id, null, true,
                id == "circuitboard" ? "trash" : "custom", null)).WithRuntimeState();
            foreach (string id in new[] { "circuitboard", "lcdscreen" })
                Assert.AreEqual("material:group:rawcopper", OutlinePage.Value(Snapshot(id), visual, profile), id);
            Assert.AreEqual((true, (int?)0), index.FindTier("circuitboard"));
            Assert.AreEqual((true, (int?)3), index.FindTier("lcdscreen"));
            Assert.IsTrue(Snapshot("plasticchunk").RecipeConsumers.Contains("lcdscreen"));
            string[] electronics = ["lcdscreen", "bundleofwires", "circuitboard"];
            Assert.AreEqual("lcdscreen", RuleSorter.Sort(electronics.Select(Snapshot), profile).Last().Id);
        }
        finally { NativeRecipes.recipes = previous; }

        static void AssertGroup(MaterialRecipeIndex index, string expectedGroup, params string[] expectedMembers)
        {
            var actual = index.DependencyGroups.Where(pair => pair.Value == expectedGroup).Select(pair => pair.Key).ToArray();
            CollectionAssert.AreEquivalent(expectedMembers, actual, expectedGroup);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClosedStonefruitPrecedesOpenFruitWithOrWithoutAnOpeningRecipe(bool hasRecipe)
    {
        var recipes = new List<Recipe> { Make("flammablepowder", "stonefruitopen") };
        if (hasRecipe) recipes.Add(Make("stonefruitopen", "stonefruitclosed"));
        var index = GameMaterialRecipes.Build(
            [("stonefruitclosed", "custom", null, null), ("stonefruitopen", "custom", "cangetwet", null),
             ("flammablepowder", "custom", "material", null)], recipes);
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        var visual = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
        ItemInfo Snapshot(string id) => index.Apply(new ItemInfo(id, id, null, true, "custom", null)).WithRuntimeState();
        Assert.AreEqual(hasRecipe, Snapshot("stonefruitclosed").RecipeConsumers.Contains("stonefruitopen"));
        Assert.AreEqual((true, (int?)(hasRecipe ? 1 : 0)), index.FindTier("stonefruitopen"));
        foreach (string id in new[] { "stonefruitclosed", "stonefruitopen", "flammablepowder" })
            Assert.AreEqual("material:group:stonefruitopen", OutlinePage.Value(Snapshot(id), visual, profile), id);

        foreach (var rules in new[] { profile, new SortProfile([visual.WithDirection(true)]) })
        foreach (var expected in new[] { new[] { "stonefruitclosed", "stonefruitopen" },
                     new[] { "stonefruitclosed", "stonefruitclosed", "stonefruitopen", "flammablepowder" } })
            CollectionAssert.AreEqual(expected, RuleSorter.Sort(expected.Reverse().Select(Snapshot), rules)
                .Select(item => item.Id).ToArray());
    }

    [TestMethod]
    public void ConsumingFinishedItemsDoesNotMakeThemMaterialsOrLoseTheirRecipeEdges()
    {
        var index = GameMaterialRecipes.Build(
            [("fabric", "custom", "material", null), ("reinforced", "material", null, null)],
            [Make("thread", "raw"), Make("fabric", "thread"), Make("reinforced", "fabric"),
                Make("canteen", "raw", "metal"), Make("lamp", "canteen"), Make("fixture", "lamp"),
                new Recipe { category = NativeCategory.Materials, result = new NativeResult { id = "panel", amount = 1 },
                    items = [Input("lamp")] }]);
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        var visual = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
        foreach (string id in new[] { "canteen", "lamp" })
        {
            var item = index.Apply(new ItemInfo(id, id, null, true, "custom", null));
            Assert.IsFalse(item.IsRecipeMaterial, id);
            Assert.IsNull(item.MaterialTier, id);
            Assert.IsNull(item.MaterialDependencyGroup, id);
            Assert.AreEqual(id == "canteen" ? "vanilla:03:liquid-containers" : "other", OutlinePage.Value(item, visual, profile), id);
            Assert.IsTrue(item.RecipeConsumers.Contains(id == "lamp" ? "fixture" : "lamp"));
        }
        Assert.AreEqual((true, (int?)1), index.FindTier("thread"));
        Assert.AreEqual((true, (int?)2), index.FindTier("fabric"));
        Assert.AreEqual((true, (int?)3), index.FindTier("reinforced"));
        Assert.AreEqual((true, (int?)4), index.FindTier("panel"));
        Assert.IsNull(index.FindDependencyGroup("panel"));
    }

    [TestMethod]
    public void BatteriesFollowOnlyConsumedInputsForwardFromSmallBattery()
    {
        (string, string?, string?, IEnumerable<CraftingQuality>?)[] definitions =
            [("smallbattery", "utility", "battery", null), ("cell", "utility", "material, BATTERY ", null),
             ("pack", "utility", "battery", null), ("salt", "material", null, null),
             ("charger", "utility", "material", null), ("spare", "utility", "battery", null)];
        var isolated = GameMaterialRecipes.Build(definitions, [Make("pack", "cell")]);
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        var visual = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
        ItemInfo Snapshot(MaterialRecipeIndex source, string id) => source.Apply(new ItemInfo(id, id, null, true,
            "utility", null)).WithRuntimeState(batteryType: "smallbattery", batteryMaxCharge: 100);
        const string battery = "vanilla:34:batteries";
        Assert.AreEqual(battery, OutlinePage.Value(Snapshot(isolated, "smallbattery"), visual, profile));
        Assert.AreNotEqual(battery, OutlinePage.Value(Snapshot(isolated, "pack"), visual, profile));

        var index = GameMaterialRecipes.Build(definitions,
            [Make("pack", "cell", "salt"), Make("cell", "smallbattery", "salt"),
                Make("smallbattery", "salt"), Make("charger", "cell"),
                new Recipe { result = new NativeResult { id = "spare", amount = 1 },
                    items = [new NativeSlot { specific = true, specificId = "smallbattery", destroyItem = false }] }]);
        foreach (string id in new[] { "charger", "salt", "spare" })
            Assert.AreNotEqual(battery, OutlinePage.Value(Snapshot(index, id), visual, profile), id);
        var input = new[] { "pack", "smallbattery", "cell" }.Select(id => Snapshot(index, id)).ToArray();
        foreach (var item in input)
        {
            Assert.IsNull(item.MaterialDependencyGroup, item.Id);
            Assert.IsFalse(item.IsRecipeMaterial, item.Id);
            Assert.AreEqual(battery, OutlinePage.Value(item, visual, profile), item.Id);
        }
        CollectionAssert.AreEqual(new[] { "smallbattery", "cell", "pack" },
            RuleSorter.Sort(input, profile).Select(item => item.Id).ToArray());
    }

    private static NativeSlot Input(string id) => new() { specific = true, specificId = id, destroyItem = true };
    private static Recipe Make(string id, params string[] inputs) => new()
    {
        category = NativeCategory.Utilities, result = new NativeResult { id = id, amount = 1 },
        items = inputs.Select(Input).ToList()
    };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FiberProvidersAndRopeChainStayTogetherWithoutMedicalInputs(bool tailoring)
    {
        var previous = NativeRecipes.recipes;
        try
        {
            NativeRecipes.SetUpRecipes();
            if (tailoring)
            {
                // Killers Tailoring adds an alternative to the vanilla rope -> string recipe.
                NativeRecipes.recipes.Add(new Recipe
                {
                    result = new NativeResult { id = "string", amount = 6 }, category = NativeCategory.Utilities,
                    items =
                    [
                        new NativeSlot { specific = true, specificId = "rippeddressing", destroyItem = true },
                        new NativeSlot { quality = new CraftingQuality("cutting", 2), destroyItem = false }
                    ]
                });
            }
            string[] providers = ["redfoliage", "dryfoliage", "musharm", "spicevineleaf", "foliage"];
            string[] ids = [.. providers, "funguschunk", "canvas", "rope", "rippeddressing", "string"];
            var definitions = ids.Select(id => (id, (string?)(id == "rippeddressing" ? "medical" : "custom"),
                (string?)(id == "rippeddressing" ? "medicine" : "material"),
                (IEnumerable<CraftingQuality>?)(providers.Contains(id) ? [new("foliage")]
                    : id == "canvas" ? [new("rippable")] : null))).ToArray();
            var index = GameMaterialRecipes.Build(definitions, NativeRecipes.recipes);
            var roles = new RecipeRoleIndex(NativeRecipes.recipes);
            var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
            var visual = profile.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
            ItemInfo Snapshot(string id)
            {
                var (_, category, tag, qualities) = definitions.Single(d => d.id == id);
                var item = roles.Apply(new ItemInfo(id, id, null, true, category, null, tags: [tag!]), qualities?.ToList());
                return index.Apply(item).WithRuntimeState();
            }

            Assert.AreEqual(tailoring, Snapshot("rippeddressing").RecipeConsumers.Contains("string"));
            Assert.IsNull(index.FindDependencyGroup("rippeddressing"));
            Assert.AreEqual("vanilla:17:dressings", OutlinePage.Value(Snapshot("rippeddressing"), visual, profile));
            foreach (string id in ids.Except(["rippeddressing"]))
                Assert.AreEqual("material:group:foliage", OutlinePage.Value(Snapshot(id), visual, profile), id);
            foreach (var rules in new[] { profile, new SortProfile([visual.WithDirection(true)]) })
            foreach (var input in new[] { ids, ids.Reverse().ToArray(), ids.Except(["funguschunk"]).ToArray(),
                         providers.Append("funguschunk").ToArray(),
                         new[] { "string", "rope", "rippeddressing", "rope", "string" },
                         new[] { "string", "canvas", "rope", "redfoliage", "rope", "foliage", "dryfoliage" } })
            {
                var order = RuleSorter.Sort(input.Select(Snapshot), rules).Select(item => item.Id).ToList();
                string message = string.Join(", ", order);
                if (input.Contains("rippeddressing")) Assert.AreEqual("rippeddressing", order.First(), message);
                if (input.Contains("rope"))
                {
                    var chain = input.Where(id => id == "rope").Concat(input.Where(id => id == "string")).ToArray();
                    CollectionAssert.AreEqual(chain, order.GetRange(order.IndexOf("rope"), chain.Length), message);
                }
                if (!input.Contains("foliage")) continue;
                var fibers = order.Where(id => id.EndsWith("foliage", StringComparison.Ordinal)).Select(id => order.IndexOf(id)).ToArray();
                Assert.AreEqual(2, fibers.Max() - fibers.Min(), message);
                if (input.Contains("funguschunk")) Assert.IsTrue(order.IndexOf("funguschunk") < order.IndexOf("foliage"), message);
                if (input.Contains("rope")) Assert.IsTrue(fibers.Max() < Math.Min(order.IndexOf("rope"), order.IndexOf("canvas")), message);
            }
        }
        finally { NativeRecipes.recipes = previous; }
    }

    [TestMethod]
    public void GroupedItemsRespectEveryConsumedInputBeforeIdSimilarityAndIgnoreToolRoles()
    {
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        ItemInfo Part(string id, string? result = null, CraftingRole role = CraftingRole.Material) =>
            new ItemInfo(id, id, null, true, null, "hat").WithRecipeAssociations(
                result == null ? null : [new KeyValuePair<string, CraftingRole>(result, role)]);
        var input = new[] { Part("finish", "raw", CraftingRole.Tool), Part("raw", "middle"),
            Part("middle", "finish"), Part("extra", "finish"), Part("left_silk"), Part("silk_right"), Part("zzz") };
        var order = RuleSorter.Sort(input, profile).Select(item => item.Id).ToList();
        Assert.IsTrue(order.IndexOf("raw") < order.IndexOf("middle"));
        Assert.IsTrue(order.IndexOf("middle") < order.IndexOf("finish"));
        Assert.IsTrue(order.IndexOf("extra") < order.IndexOf("finish"));
        Assert.AreEqual(1, Math.Abs(order.IndexOf("left_silk") - order.IndexOf("silk_right")));
        CollectionAssert.AreEqual(order, RuleSorter.Sort(input.Reverse(), profile).Select(item => item.Id).ToList());
    }

    [TestMethod]
    public void RecyclingCycleKeepsExternalIngredientsBeforeAndProductsAfterTheLoop()
    {
        var index = new MaterialRecipeIndex(["ore"],
        [
            new("plate", 1, [["ore"]]), new("plate", 1, [["rolled"]]),
            new("rolled", 1, [["plate"]]), new("finish", 1, [["rolled"]])
        ]);
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        string[] ids = ["finish", "rolled", "plate", "ore"];
        var input = ids.Select(id => index.Apply(new ItemInfo(id, id, null, true, "material", null))).ToArray();
        CollectionAssert.AreEqual(ids.Reverse().ToArray(), RuleSorter.Sort(input, profile).Select(item => item.Id).ToArray());
    }

    private static ItemInfo Snapshot(string id, MaterialFamily family) =>
        new ItemInfo(id, id, null, true, null, null).WithMaterialFamily(family);
}
