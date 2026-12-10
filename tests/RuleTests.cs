using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace SorterTests;

[TestClass]
public sealed class RuleTests
{
    [TestMethod]
    [DataRow(false, "mod-b", "mod-a")]
    [DataRow(true, "mod-a", "mod-b")]
    public void ModRuleKeepsVanillaFirstAndAppliesDirectionToTheOtherMods(bool descending, string second, string third)
    {
        var native = Item("vanilla", "water", "hat", true);
        var modA = new ItemInfo("mod-a", "A", "A", false, "container", "arms", modId: "example.a");
        var modB = new ItemInfo("mod-b", "B", "B", false, "container", "arms", modId: "example.b");
        var profile = new SortProfile(new[] { new SortRule(RuleKind.ModName, descending, new[] { "example.b", "example.a" }) });
        var result = InventorySortApi.Sort(new[] { modA, modB, native }, profile).Select(item => item.Id).ToArray();
        CollectionAssert.AreEqual(new[] { "vanilla", second, third }, result);
    }

    [TestMethod]
    public void VanillaOnlyHasPriorityWhenTheModRuleIsReached()
    {
        var native = Item("vanilla", "water", "hat", true);
        var sameCategoryMod = Item("mod-water", "water", "hat");
        var earlierCategoryMod = Item("mod-container", "container", "arms");
        var input = new[] { earlierCategoryMod, sameCategoryMod, native };
        var categoryOnly = new SortProfile(new[] { new SortRule(RuleKind.Category) });
        CollectionAssert.AreEqual(input, InventorySortApi.Sort(input, categoryOnly).ToArray());
        CollectionAssert.AreEqual(input, InventorySortApi.Sort(input, new SortProfile(Array.Empty<SortRule>())).ToArray());
        CollectionAssert.AreEqual(new[] { earlierCategoryMod, native, sameCategoryMod },
            InventorySortApi.Sort(input, ProfileStore.Load(Path.Combine(AppContext.BaseDirectory, "rules"))).ToArray());
    }

    [TestMethod]
    public void RankedCategoriesThenEquipmentBreakTies()
    {
        var profile = new SortProfile(new[] {
            new SortRule(RuleKind.Category, orderedValues: new[] { "medical", "custom" }),
            new SortRule(RuleKind.EquipmentSlot, orderedValues: new[] { "outertorso", "hat" }),
        });
        var input = new[] { Item("custom", "custom", "outertorso"), Item("hat", "medical", "hat"),
            Item("body", "Medical", "outertorso"), Item("unknown", null, null) };
        var result = InventorySortApi.Sort(input, profile).Select(item => item.Id).ToArray();
        CollectionAssert.AreEqual(new[] { "body", "hat", "custom", "unknown" }, result);
        Assert.AreEqual("custom", input[0].Id);
    }

    [TestMethod]
    public void GenericSortPreservesIdenticalKeysAndProjectsOnce()
    {
        var profile = new SortProfile(new[] { new SortRule(RuleKind.Category, true) });
        string[] input = { "b", "a", "c" };
        int calls = 0;
        var result = InventorySortApi.Sort(input, id => {
            calls++;
            return Item(id, id == "a" ? null : "tools", null);
        }, profile);
        CollectionAssert.AreEqual(new[] { "b", "c", "a" }, result.ToArray());
        Assert.AreEqual(input.Length, calls);
    }

    [TestMethod]
    public void RuleFilesRoundTripInFilenameOrderAndKeepPreviousSet()
    {
        WithRuleDirectory(directory =>
        {
            var profile = new SortProfile(new[] {
                new SortRule(RuleKind.EquipmentSlot, true, new[] { "hat", "outertorso" }),
                new SortRule(RuleKind.Category),
            });
            ProfileStore.Save(directory, profile);
            Assert.AreEqual(2, Directory.GetFiles(directory, "*.json").Length);
            string slots = Path.Combine(directory, "0001.json");
            string categories = Path.Combine(directory, "0002.json");
            File.Move(slots, Path.Combine(directory, "0003-equipmentslot.json"));
            File.WriteAllText(categories, "{\"kind\":\"Category\",\"orderedValues\":[\"medical\",\"tool\"]}");
            var updated = ProfileStore.Load(directory);
            CollectionAssert.AreEqual(new[] { RuleKind.Category, RuleKind.EquipmentSlot }, updated.Rules.Select(x => x.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { "medical", "tool" }, updated.Rules[0].OrderedValues.ToArray());
            Assert.IsTrue(updated.Rules[1].Descending);
            CollectionAssert.AreEqual(new[] { "hat", "outertorso" }, updated.Rules[1].OrderedValues.ToArray());

            ProfileStore.Save(directory, new SortProfile(Array.Empty<SortRule>()));
            Assert.AreEqual(0, ProfileStore.Load(directory).Rules.Count);
            Assert.AreEqual(2, Directory.GetFiles(directory + ".bak", "*.json").Length);
        });
    }

    [TestMethod]
    public void IdClusterStagesKeepTheirOrderAndDirectionsAcrossJsonRoundTrip()
    {
        WithRuleDirectory(directory =>
        {
            var profile = new SortProfile(new[] {
                new SortRule(RuleKind.IdCluster, descending: true), new SortRule(RuleKind.Name),
                new SortRule(RuleKind.IdCluster),
            });
            var zincZ = new ItemInfo("zinc", "Z", null, true, null, null);
            var apple = new ItemInfo("apple", "M", null, true, null, null);
            var zincA = new ItemInfo("ZINC", "A", null, true, null, null);
            var input = new[] { zincZ, apple, zincA };

            ProfileStore.Save(directory, profile);
            var loaded = InventorySortApi.LoadRuleDirectory(directory);

            var files = Directory.GetFiles(directory, "*.json").OrderBy(path => path, StringComparer.Ordinal);
            CollectionAssert.AreEqual(new[] { "IdCluster", "Name", "IdCluster" },
                files.Select(path => (string?)JObject.Parse(File.ReadAllText(path))["kind"]).ToArray());
            CollectionAssert.AreEqual(new[] { RuleKind.IdCluster, RuleKind.Name, RuleKind.IdCluster },
                loaded.Rules.Select(rule => rule.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { true, false, false }, loaded.Rules.Select(rule => rule.Descending).ToArray());
            CollectionAssert.AreEqual(new[] { apple, zincA, zincZ }, InventorySortApi.Sort(input, loaded).ToArray());
        });
    }

    [TestMethod]
    public void ExternalRulesUseJsonNameThenFilenameAndSurviveSave()
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "0001-name.json"), "{\"name\":\"医疗用品优先\",\"kind\":\"Category\",\"orderedValues\":[\"medical\"]}");
            File.WriteAllText(Path.Combine(directory, "0002-equipment.json"), "{\"kind\":\"EquipmentSlot\"}");
            File.WriteAllText(Path.Combine(directory, "0003-weight.json"), "{\"name\":\"  \",\"kind\":\"Weight\"}");

            var active = InventorySortApi.CurrentProfile;
            var singleRule = InventorySortApi.LoadRuleFile(Path.Combine(directory, "0002-equipment.json"));
            Assert.AreEqual(RuleKind.EquipmentSlot, singleRule.Kind);
            Assert.AreEqual("0002-equipment", singleRule.DisplayName);
            var profile = InventorySortApi.LoadRuleDirectory(directory);
            Assert.AreSame(active, InventorySortApi.CurrentProfile);
            Assert.AreEqual(RuleKind.Category, profile.Rules[0].Kind);
            CollectionAssert.AreEqual(new[] { "医疗用品优先", "0002-equipment", "0003-weight" },
                profile.Rules.Select(rule => rule.DisplayName).ToArray());
            var input = new[] { Item("tool", "tool", null), Item("bandage", "medical", null) };
            Assert.AreEqual("bandage", InventorySortApi.Sort(input, profile)[0].Id);

            ProfileStore.Save(directory, profile);
            CollectionAssert.AreEquivalent(new[] { "0001.json", "0002.json", "0003.json" },
                Directory.GetFiles(directory).Select(Path.GetFileName).ToArray());
            var reloaded = ProfileStore.Load(directory);
            CollectionAssert.AreEqual(profile.Rules.Select(rule => rule.DisplayName).ToArray(),
                reloaded.Rules.Select(rule => rule.DisplayName).ToArray());
        });
    }

    [TestMethod]
    public void MissingOrEmptyDirectoryHasNoRulesAndCreatesNoFiles()
    {
        WithRuleDirectory(directory =>
        {
            Assert.AreEqual(0, SortProfile.Default.Rules.Count);
            Assert.AreEqual(0, ProfileStore.Load(directory).Rules.Count);
            Assert.IsFalse(Directory.Exists(directory));
            Directory.CreateDirectory(directory + ".bak");
            File.WriteAllText(Path.Combine(directory + ".bak", "0001.json"), "{\"kind\":\"Category\"}");
            Assert.AreEqual(0, ProfileStore.Load(directory).Rules.Count);
            Assert.IsFalse(Directory.Exists(directory));
            Directory.CreateDirectory(directory);
            Assert.AreEqual(0, ProfileStore.Load(directory).Rules.Count);
            Assert.AreEqual(0, Directory.GetFiles(directory).Length);
        });
    }

    [TestMethod]
    public void StartupRulesLoadInPriorityOrder()
    {
        var profile = InventorySortApi.LoadRuleDirectory(Path.Combine(AppContext.BaseDirectory, "rules"));
        CollectionAssert.AreEqual(new[] { RuleKind.Category, RuleKind.EquipmentSlot, RuleKind.ModName, RuleKind.Name, RuleKind.Id },
            profile.Rules.Select(rule => rule.Kind).ToArray());
        CollectionAssert.Contains(profile.Rules[0].OrderedValues.ToArray(), "medical");
        CollectionAssert.Contains(profile.Rules[1].OrderedValues.ToArray(), "outertorso");
        Assert.IsTrue(profile.Rules.All(rule => !string.IsNullOrWhiteSpace(rule.DisplayName)));
    }

    [TestMethod]
    public void CandidateFilesCoverAllRuleKindsWithoutChangingStartupRules()
    {
        var active = InventorySortApi.CurrentProfile;
        var candidates = InventorySortApi.LoadRuleDirectory(Path.Combine(AppContext.BaseDirectory, "rule-candidates"));
        CollectionAssert.AreEquivalent(Enum.GetValues<RuleKind>(), candidates.Rules.Select(rule => rule.Kind).Distinct().ToArray());
        Assert.IsTrue(candidates.Rules.All(rule => !string.IsNullOrWhiteSpace(rule.DisplayName)));
        var scripts = candidates.Rules.SelectMany(rule => rule.Groups).Select(group => group.Condition).ToArray();
        Assert.IsTrue(scripts.Length > 0 && scripts.All(script => script != null));
        var references = scripts.SelectMany(script => script!.References).ToArray();
        foreach (var expected in new[] { "quality:cutting", "field:HasAmmo:true", "field:HasBattery:true", "field:HasLiquid:true", "role:material", "role:tool" })
            Assert.IsTrue(references.Contains(expected, StringComparer.OrdinalIgnoreCase), expected);
        Assert.IsTrue(candidates.Rules.Any(rule => rule.Kind == RuleKind.AmmoRounds));
        Assert.IsTrue(candidates.Rules.Any(rule => rule.Kind == RuleKind.BatteryCharge));
        Assert.IsTrue(candidates.Rules.Any(rule => rule.Kind == RuleKind.LiquidTotal));
        Assert.IsTrue(candidates.Rules.Any(rule => rule.Kind == RuleKind.AmmoMaxRounds));
        Assert.IsTrue(candidates.Rules.Any(rule => rule.Kind == RuleKind.BatteryMaxCharge));
        Assert.IsTrue(candidates.Rules.Any(rule => rule.Kind == RuleKind.LiquidCapacity));
        CollectionAssert.Contains(candidates.Rules.Single(rule => rule.Kind == RuleKind.Category).OrderedValues.ToArray(), "medical");
        Assert.AreSame(active, InventorySortApi.CurrentProfile);
    }

    [TestMethod]
    public void GroupRuleSortsByFirstMatchAndSurvivesEditingAndSaving()
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "0001.json");
            File.WriteAllText(path, """
                {"kind":"Group","groups":[
                  {"name":"Medical hats", "match":{"Category":["medical"],"EquipmentSlot":["hat","eyes"]}},
                  {"name":"Other medical", "match":{"Category":["medical"]}},
                  {"name":"Workshop", "match":{"Tag":["workshop"],"ModId":["Example.Mod"],"Quality":["hammering"]}}
                ]}
                """);
            var rule = InventorySortApi.LoadRuleFile(path);
            var input = new[] {
                Item("plain", "tools", "hat"),
                new ItemInfo("bench", "Bench", "Example", false, "tools", null, tags: new[] { "Workshop" }, modId: "example.mod", craftingQualities: new[] { new KeyValuePair<string, double>("hammering", 10) }),
                Item("medical-other", "MEDICAL", "arms"),
                Item("medical-hat", "medical", "eyes"),
            };
            var ascending = new SortProfile(new[] { rule });
            CollectionAssert.AreEqual(new[] { "medical-hat", "medical-other", "bench", "plain" },
                InventorySortApi.Sort(input, ascending).Select(item => item.Id).ToArray());

            ProfileStore.Save(directory, new SortProfile(new[] { rule.WithDirection(true) }));
            var reloaded = InventorySortApi.LoadRuleDirectory(directory);
            Assert.AreEqual(3, reloaded.Rules[0].Groups.Count);
            CollectionAssert.AreEqual(new[] { "bench", "medical-other", "medical-hat", "plain" },
                InventorySortApi.Sort(input, reloaded).Select(item => item.Id).ToArray());
        });
    }

    [TestMethod]
    public void RuntimeAmmoBatteryAndLiquidFieldsCanBeGroupedAndSorted()
    {
        var empty = Item("empty", "utility", null);
        var loaded = Item("loaded", "utility", null).WithRuntimeState(
            ammoRounds: 4, ammoMaxRounds: 12, ammoType: "Rifle",
            batteryCharge: 40, batteryMaxCharge: 100, batteryType: "mediumbattery",
            liquidTotal: 250, liquidCapacity: 500,
            liquidContents: new[] { new KeyValuePair<string, double>("water", 250) });
        var groups = new SortRule(new[] {
            new RuleGroup("Loaded", new Dictionary<RuleMatchField, IReadOnlyList<string>> {
                [RuleMatchField.HasAmmo] = new[] { "true" },
                [RuleMatchField.AmmoRounds] = new[] { "4" },
                [RuleMatchField.HasBattery] = new[] { "true" },
                [RuleMatchField.HasLiquid] = new[] { "true" },
                [RuleMatchField.Liquid] = new[] { "water" },
            })
        });
        CollectionAssert.AreEqual(new[] { "loaded", "empty" },
            InventorySortApi.Sort(new[] { empty, loaded }, new SortProfile(new[] { groups })).Select(item => item.Id).ToArray());
        var rounds = InventorySortApi.Sort(new[] { loaded, empty }, new SortProfile(new[] { new SortRule(RuleKind.AmmoRounds, true) }));
        Assert.AreEqual("loaded", rounds[0].Id);
        var batterySorted = InventorySortApi.Sort(new[] { loaded, empty }, new SortProfile(new[] { new SortRule(RuleKind.BatteryCharge, true) }));
        Assert.AreEqual("loaded", batterySorted[0].Id);
        var liquidSorted = InventorySortApi.Sort(new[] { loaded, empty }, new SortProfile(new[] { new SortRule(RuleKind.LiquidTotal, true) }));
        Assert.AreEqual("loaded", liquidSorted[0].Id);
    }
    [TestMethod]
    public void RuntimeCandidatesDistinguishEmptyItemsFromUnknownState()
    {
        var unknown = Item("unknown", null, null);
        var empty = Item("empty", null, null).WithRuntimeState(ammoRounds: 0, batteryCharge: 0,
            liquidContents: Array.Empty<KeyValuePair<string, double>>());
        var contents = new[] {
            new KeyValuePair<string, double>("water", 50),
            new KeyValuePair<string, double>("Water", 25),
            new KeyValuePair<string, double>("milk", 10),
            new KeyValuePair<string, double>("discarded", 0),
        };
        var filled = Item("filled", null, null).WithRuntimeState(ammoRounds: 4, batteryCharge: 0,
            batteryMaxCharge: 100, batteryType: "mediumbattery", liquidContents: contents);
        contents[0] = new KeyValuePair<string, double>("water", 999);

        Assert.AreEqual(75d, filled.LiquidContents["WATER"]);
        Assert.AreEqual(85d, filled.LiquidTotal);
        Assert.AreEqual(0d, empty.LiquidTotal);
        Assert.IsNull(unknown.LiquidTotal);
        Assert.IsFalse(filled.LiquidContents.ContainsKey("discarded"));

        foreach (string file in new[] { "0013.json", "0014.json", "0015.json", "0016.json", "0018.json" })
        {
            var rule = InventorySortApi.LoadRuleFile(Path.Combine(AppContext.BaseDirectory, "rule-candidates", file));
            var sorted = InventorySortApi.Sort(new[] { unknown, empty, filled }, new SortProfile(new[] { rule }));
            CollectionAssert.AreEqual(new[] { "filled", "empty", "unknown" }, sorted.Select(item => item.Id).ToArray(), file);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LiquidContentsGroupsPureLiquidsAcrossItemIdsAndKeepsStateOrder(bool descending)
    {
        var jug = Container("jug", 100, ("water", 75));
        var flask = Container("flask", 20, ("WATER", 5));
        var juice = Container("bottle", 20, ("juice", 10));
        var amber = Container("jar", 20, ("amber", 1));
        var resin = Container("vial", 20, ("Resin", 2));
        var empty = Container("empty", 20);
        var missing = Item("missing", null, null);
        var input = new[] { missing, resin, jug, empty, juice, amber, flask };
        var profile = new SortProfile(new[] { new SortRule(RuleKind.LiquidContents, descending) });

        var expected = descending ? new[] { juice, jug, flask, resin, amber, empty, missing }
                                  : new[] { jug, flask, juice, amber, resin, empty, missing };
        CollectionAssert.AreEqual(expected, InventorySortApi.Sort(input, profile).ToArray());
    }

    [TestMethod]
    public void PackagedLiquidRuleGroupsDifferentWaterTypesBeforeComparingIds()
    {
        var candidate = InventorySortApi.LoadRuleFile(Path.Combine(AppContext.BaseDirectory, "rule-candidates", "0022.json"));
        var profile = new SortProfile(new[] { candidate });
        ItemInfo Bottle(string id) => Item(id, null, null)
            .WithRuntimeState(liquidContents: new[] { new KeyValuePair<string, double>(id, 100) })
            .WithLiquidQualities(liquid => liquid == "disinfectant" ? new[] { "disinfectant" } : new[] { "water" });

        var result = InventorySortApi.Sort(new[] { Bottle("water"), Bottle("disinfectant"), Bottle("carbonatedwater") }, profile);
        CollectionAssert.AreEqual(new[] { "disinfectant", "carbonatedwater", "water" }, result.Select(item => item.Id).ToArray());
    }

    [TestMethod]
    public void LiquidContentsComparesAllMixtureQualitiesThenComponentsAndLeavesTiesToNextRule()
    {
        var jug = Container("jug", 500, ("water", 10), ("alcohol", 200), ("juice", 0));
        var flask = Container("flask", 10, ("ALCOHOL", 1), ("WATER", 5), ("juice", -1));
        var tinted = Container("tinted", 30, ("water", 5), ("ink", 1), ("alcohol", 2));
        var pure = Container("pure", 20, ("tincture", 1));
        var input = new[] { pure, jug, tinted, flask };
        var ascending = new SortProfile(new[] { new SortRule(RuleKind.LiquidContents) });
        var descendingThenId = new SortProfile(new[] { new SortRule(RuleKind.LiquidContents, true), new SortRule(RuleKind.Id) });

        CollectionAssert.AreEqual(new[] { tinted, jug, flask, pure }, InventorySortApi.Sort(input, ascending).ToArray());
        CollectionAssert.AreEqual(new[] { pure, flask, jug, tinted }, InventorySortApi.Sort(input, descendingThenId).ToArray());
    }

    [TestMethod]
    [DataRow("{\"kind\":\"Group\"}")]
    [DataRow("{\"kind\":\"Group\",\"groups\":[{\"name\":\"Broken\",\"match\":{\"Typo\":[\"value\"]}}]}")]
    [DataRow("{\"kind\":\"Group\",\"groups\":[{\"name\":\"Broken\",\"match\":{\"Id\":[1]}}]}")]
    public void InvalidGroupRuleReportsItsPath(string json)
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            string invalid = Path.Combine(directory, "broken.json");
            File.WriteAllText(invalid, json);
            var error = Assert.ThrowsExactly<InvalidDataException>(() => InventorySortApi.LoadRuleFile(invalid));
            StringAssert.Contains(error.Message, invalid);
        });
    }

    [TestMethod]
    public void InvalidRuleReportsItsPath()
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            string invalid = Path.Combine(directory, "0001.json");
            File.WriteAllText(invalid, "{\"kind\":\"Unknown\"}");
            var error = Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.Load(directory));
            StringAssert.Contains(error.Message, invalid);
        });
    }

    [TestMethod]
    public void CustomAndExistingTagsCanBePrioritiesInTheSameRule()
    {
        WithRuleDirectory(directory =>
        {
            var tools = new CustomTag("工具", new[] { " machete ", "MACHETE", "", "future_mod_tool" });
            CollectionAssert.AreEquivalent(new[] { "machete", "future_mod_tool" }, tools.ItemIds.ToArray());
            RuleGroup Tagged(RuleMatchField source, string value) => new(value,
                new Dictionary<RuleMatchField, IReadOnlyList<string>> { [source] = new[] { value } });
            var rule = new SortRule(new[] { Tagged(RuleMatchField.CustomTag, "工具"), Tagged(RuleMatchField.Tag, "工具") }, displayName: "工具优先");
            ProfileStore.Save(directory, new SortProfile(new[] { rule }, new[] { tools }));
            var loaded = InventorySortApi.LoadRuleDirectory(directory);
            var native = new ItemInfo("game_tool", "Game tool", null, true, null, null, tags: new[] { "工具" });
            var input = new[] { Item("machete_part", null, null), native, Item("Machete", null, null) };
            var ordered = InventorySortApi.Sort(input, loaded);
            CollectionAssert.AreEqual(new[] { input[2], native, input[0] }, ordered.ToArray());
            Assert.IsTrue(RuleSorter.CreateComparer(loaded).Compare(input[2], native) < 0);
            CollectionAssert.AreEqual(new[] { native, input[0], input[2] },
                InventorySortApi.Sort(input, new SortProfile(loaded.Rules)).ToArray());

            // Reload membership independently of the rule file (including IDs from unloaded mods).
            var updated = new SortProfile(loaded.Rules, new[] { new CustomTag("工具", new[] { "machete_part" }) });
            ProfileStore.Save(directory, updated);
            CollectionAssert.AreEqual(input, InventorySortApi.Sort(input, ProfileStore.Load(directory)).ToArray());
            Assert.IsTrue(Directory.GetFiles(Path.Combine(directory + ".bak", "tags"), "*.json").Length > 0);
            Assert.AreEqual("future_mod_tool", loaded.CustomTags.Single().ItemIds.Single(id => id == "future_mod_tool"));
        });
    }

    [TestMethod]
    public void TagDefinitionsPersistWithNoActiveRules()
    {
        WithRuleDirectory(directory =>
        {
            var profile = new SortProfile(Array.Empty<SortRule>(), new[] { new CustomTag("备用", new[] { "my_mod.blade" }) });
            ProfileStore.Save(directory, profile);
            Assert.AreEqual(0, Directory.GetFiles(directory, "*.json").Length);
            var reloaded = ProfileStore.Load(directory);
            Assert.AreEqual(0, reloaded.Rules.Count);
            Assert.AreEqual("my_mod.blade", reloaded.CustomTags.Single().ItemIds.Single());
        });
    }

    [TestMethod]
    public void ShippedDefaultDynamicGroupIsAvailable()
    {
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(AppContext.BaseDirectory, "rules"));
        var tag = profile.CustomTags.Single(custom => custom.Name == "动态工具");
        var tool = Item("tool", null, null).WithCraftingRoles(CraftingRole.Tool);
        var material = Item("material", null, null).WithCraftingRoles(CraftingRole.Material);
        var materialTool = Item("material_tool", null, null).WithCraftingRoles(CraftingRole.Tool | CraftingRole.Material);
        var cutterHammer = new ItemInfo("multi", null, null, true, null, null,
            craftingQualities: new[] { new KeyValuePair<string, double>("cutting", 1), new KeyValuePair<string, double>("hammering", 1) });
        var plain = Item("plain", null, null);
        Assert.IsTrue(profile.HasCustomTag(tool, tag.Name));
        Assert.IsTrue(profile.HasCustomTag(cutterHammer, tag.Name));
        Assert.IsFalse(profile.HasCustomTag(material, tag.Name));
        Assert.IsFalse(profile.HasCustomTag(materialTool, tag.Name));
        Assert.IsFalse(profile.HasCustomTag(plain, tag.Name));
        Assert.AreEqual(0, ProfileStore.Load(Path.Combine(AppContext.BaseDirectory, "rules")).CustomTags.Count(custom => custom.Name == "动态工具"));
    }

    [TestMethod]
    public void PlayerTagsWinOverShippedDefaults()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "defaults-" + Guid.NewGuid().ToString("N"));
        string rules = Path.Combine(root, "rules");
        string defaults = Path.Combine(root, "default-tags");
        Directory.CreateDirectory(Path.Combine(rules, "tags"));
        Directory.CreateDirectory(defaults);
        try
        {
            File.WriteAllText(Path.Combine(defaults, "default.json"), "{\"name\":\"动态工具\",\"itemIds\":[\"from_default\"]}");
            File.WriteAllText(Path.Combine(rules, "tags", "player.json"), "{\"name\":\"动态工具\",\"itemIds\":[\"from_player\"]}");
            var merged = ProfileStore.LoadWithDefaults(rules);
            Assert.AreEqual("from_player", merged.CustomTags.Single().ItemIds.Single());
            Assert.IsFalse(ProfileStore.Load(rules).CustomTags.Any(tag => tag.ItemIds.Contains("from_default")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void SavingSplitsCustomTagsAndScriptsIntoTheirOwnFiles()
    {
        WithRuleDirectory(directory =>
        {
            const string groupScript = "return role('tool');";
            const string tagScript = "return group('Tools');";
            var rule = new SortRule(new[] { new RuleGroup("Tools", new DynamicTagCondition(groupScript)) }, displayName: "Workshop");
            var profile = new SortProfile(new[] { rule }, new[]
            {
                new CustomTag("Tools", new[] { "machete" }),
                new CustomTag("Fluid", Array.Empty<string>(), new DynamicTagCondition(tagScript)),
            });
            ProfileStore.Save(directory, profile);

            string ruleFile = Path.Combine(directory, "0001.json");
            string ruleJson = File.ReadAllText(ruleFile);
            Assert.IsFalse(ruleJson.Contains("\"script\"", StringComparison.Ordinal));
            string ruleScript = JObject.Parse(ruleJson)["groups"]![0]!["scriptFile"]!.Value<string>()!;
            Assert.AreEqual(groupScript, File.ReadAllText(Path.Combine(directory, ruleScript.Replace('/', Path.DirectorySeparatorChar))));

            string[] tagFiles = Directory.GetFiles(Path.Combine(directory, "tags"), "*.json");
            Assert.AreEqual(2, tagFiles.Length);
            Assert.IsFalse(File.Exists(Path.Combine(directory, "tags", "definitions.json")));
            var scriptTag = tagFiles.Select(File.ReadAllText).Select(JObject.Parse).Single(tag => tag["scriptFile"] != null);
            string tagScriptPath = scriptTag["scriptFile"]!.Value<string>()!;
            Assert.AreEqual(tagScript, File.ReadAllText(Path.Combine(directory, tagScriptPath.Replace('/', Path.DirectorySeparatorChar))));

            var reloaded = ProfileStore.Load(directory);
            Assert.AreEqual(groupScript, reloaded.Rules.Single().Groups.Single().Condition!.Script);
            Assert.AreEqual(tagScript, reloaded.CustomTags.Single(tag => tag.Name == "Fluid").Condition!.Script);
            Assert.AreEqual("machete", reloaded.CustomTags.Single(tag => tag.Name == "Tools").ItemIds.Single());
        });
    }

    [TestMethod]
    public void LegacyInlineScriptsLoadAndMigrateToScriptFiles()
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(Path.Combine(directory, "tags"));
            File.WriteAllText(Path.Combine(directory, "0001.json"),
                "{\"kind\":\"Group\",\"groups\":[{\"name\":\"Old\",\"script\":\"return quality('cutting');\"}]}");
            File.WriteAllText(Path.Combine(directory, "tags", "definitions.json"),
                "{\"Tools\":[\"machete\"],\"Fluid\":{\"itemIds\":[\"bottle\"],\"script\":\"return tag('metal');\"}}");
            var profile = ProfileStore.Load(directory);
            Assert.AreEqual("return quality('cutting');", profile.Rules.Single().Groups.Single().Condition!.Script);
            Assert.AreEqual(2, profile.CustomTags.Count);

            ProfileStore.Save(directory, profile);
            Assert.IsFalse(File.Exists(Path.Combine(directory, "tags", "definitions.json")));
            Assert.AreEqual(2, Directory.GetFiles(Path.Combine(directory, "tags"), "*.json").Length);
            var reloaded = ProfileStore.Load(directory);
            Assert.AreEqual("return quality('cutting');", reloaded.Rules.Single().Groups.Single().Condition!.Script);
            Assert.AreEqual("return tag('metal');", reloaded.CustomTags.Single(tag => tag.Name == "Fluid").Condition!.Script);
        });
    }

    [TestMethod]
    public void ScriptFilesStayInsideTheRuleDirectory()
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "0001.json"),
                "{\"kind\":\"Group\",\"groups\":[{\"name\":\"Bad\",\"scriptFile\":\"../outside.js\"}]}");
            var error = Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.Load(directory));
            StringAssert.Contains(error.Message, "leaves the rule directory");

            File.WriteAllText(Path.Combine(directory, "0001.json"),
                "{\"kind\":\"Group\",\"groups\":[{\"name\":\"Missing\",\"scriptFile\":\"scripts/missing.js\"}]}");
            error = Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.Load(directory));
            StringAssert.Contains(error.Message, "was not found");
        });
    }

    [TestMethod]
    public void SaveFallsBackWhenTheRuleDirectoryCannotBeRenamed()
    {
        if (!OperatingSystem.IsWindows()) return;
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            ProfileStore.Save(directory, new SortProfile(new[] { new SortRule(RuleKind.Category) }));
            using var handle = CreateFile(directory, 0x80000000, 0x3, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            Assert.IsFalse(handle.IsInvalid, "Could not open the directory handle for the fallback check.");
            Assert.ThrowsExactly<IOException>(() => Directory.Move(directory, directory + "-locked"));
            ProfileStore.Save(directory, new SortProfile(new[] { new SortRule(RuleKind.Name) }));
            Assert.AreEqual(RuleKind.Name, ProfileStore.Load(directory).Rules.Single().Kind);
        });
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    private static void WithRuleDirectory(Action<string> test)
    {
        string root = Path.Combine(AppContext.BaseDirectory, "irs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            test(Path.Combine(root, "rules"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ItemInfo Container(string id, double capacity, params (string Id, double Amount)[] contents) =>
        Item(id, null, null).WithRuntimeState(liquidCapacity: capacity,
            liquidContents: contents.Select(part => new KeyValuePair<string, double>(part.Id, part.Amount)))
            .WithLiquidQualities(liquid => liquid.ToLowerInvariant() switch {
                "water" => new[] { "Solvent", "drink" },
                "juice" => new[] { "drink", "vitamin" },
                "alcohol" => new[] { "flammable", "solvent" },
                "tincture" => new[] { "solvent", "drink", "flammable" },
                "resin" => Array.Empty<string>(),
                _ => null,
            });

    private static ItemInfo Item(string id, string? category, string? slot, bool native = false) =>
        new(id, id, native ? "Casualties: Unknown" : "Example Mod", native, category, slot);
}
