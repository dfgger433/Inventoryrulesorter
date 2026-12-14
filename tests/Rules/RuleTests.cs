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
        var categoryThenMod = new SortProfile(new[] { new SortRule(RuleKind.Category), new SortRule(RuleKind.ModName) });
        CollectionAssert.AreEqual(new[] { earlierCategoryMod, native, sameCategoryMod },
            InventorySortApi.Sort(input, categoryThenMod).ToArray());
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
    public void RuleFilesRoundTripInExplicitOrderAndKeepPreviousSet()
    {
        WithRuleDirectory(directory =>
        {
            var profile = new SortProfile(new[] {
                new SortRule(RuleKind.EquipmentSlot, true, new[] { "hat", "outertorso" }),
                new SortRule(RuleKind.Category),
            });
            ProfileStore.Save(directory, profile);
            CollectionAssert.AreEqual(new[] { RuleKind.EquipmentSlot, RuleKind.Category },
                ProfileStore.Load(directory).Rules.Select(rule => rule.Kind).ToArray());

            string slots = Path.Combine(directory, "equipment-slot.json");
            string categories = Path.Combine(directory, "category.json");
            Assert.IsNull(JObject.Parse(File.ReadAllText(slots))["order"]);
            Assert.IsNull(JObject.Parse(File.ReadAllText(categories))["order"]);
            File.WriteAllText(Path.Combine(directory, "enabled.json"), """{"enabled":["category.json","equipment-slot.json"]}""");
            File.WriteAllText(categories, "{\"order\":0,\"kind\":\"Category\",\"orderedValues\":[\"medical\",\"tool\"]}");
            var updated = ProfileStore.Load(directory);
            CollectionAssert.AreEqual(new[] { RuleKind.Category, RuleKind.EquipmentSlot }, updated.Rules.Select(x => x.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { "medical", "tool" }, updated.Rules[0].OrderedValues.ToArray());
            Assert.IsTrue(updated.Rules[1].Descending);
            CollectionAssert.AreEqual(new[] { "hat", "outertorso" }, updated.Rules[1].OrderedValues.ToArray());

            ProfileStore.Save(directory, new SortProfile(Array.Empty<SortRule>()));
            Assert.AreEqual(0, ProfileStore.Load(directory).Rules.Count);
            CollectionAssert.AreEqual(updated.Rules.Select(rule => rule.Kind).ToArray(),
                ProfileStore.Load(directory + ".bak").Rules.Select(rule => rule.Kind).ToArray());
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

            string[] names = { "id-cluster.json", "name.json", "id-cluster-2.json" };
            CollectionAssert.AreEqual(names, JObject.Parse(File.ReadAllText(Path.Combine(directory, "enabled.json")))["enabled"]!.ToObject<string[]>()!);
            var files = names.Select(name => JObject.Parse(File.ReadAllText(Path.Combine(directory, name)))).ToArray();
            Assert.IsTrue(files.All(document => document["order"] == null));
            CollectionAssert.AreEqual(new[] { "IdCluster", "Name", "IdCluster" },
                files.Select(document => (string?)document["kind"]).ToArray());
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
            CollectionAssert.AreEquivalent(new[] { "enabled.json", "0001-name.json", "0002-equipment.json", "0003-weight.json" },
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
    public void FreshInstallLoadsSourceModThenVisualRule()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "rules");
        Assert.IsFalse(Directory.Exists(Path.Combine(AppContext.BaseDirectory, "rule-candidates")));
        Assert.IsFalse(Directory.Exists(Path.Combine(AppContext.BaseDirectory, "default-tags")));
        string defaults = Path.Combine(directory, "tags", "defaults");
        string[] presets = ["visual-similarity", "tool", "material", "equipment", "container", "liquid-container", "fallback", "vanilla", "other"];
        AssertBundledFiles(defaults, presets.Select(name => name + ".json").ToArray());
        AssertBundledFiles(Path.Combine(AppContext.BaseDirectory, "rules", "scripts"),
            presets.Select(name => name + ".js").Append("custom-names.json").ToArray());
        Assert.IsFalse(Directory.Exists(Path.Combine(AppContext.BaseDirectory, "scripts")));
        CollectionAssert.AreEqual(new[] { "mod-name.json", "visual-similarity.json" },
            JObject.Parse(File.ReadAllText(Path.Combine(directory, "enabled.json")))["enabled"]!.ToObject<string[]>()!);

        var profile = ProfileStore.LoadWithDefaults(directory);
        CollectionAssert.AreEqual(new[] { RuleKind.ModName, RuleKind.VisualSimilarity },
            profile.Rules.Select(rule => rule.Kind).ToArray());
        Assert.IsFalse(profile.Rules[0].Descending);
        var visual = profile.Rules[1];
        Assert.IsFalse(visual.Descending);
        Assert.AreEqual("rule.name.VisualSimilarity", visual.DisplayName);
        CollectionAssert.AreEquivalent(presets.Select(id => "tag.name." + id).ToArray(),
            profile.CustomTags.Select(tag => tag.Name).ToArray());
        var tag = profile.CustomTags.Single(tag => tag.Name == BuiltInTags.Visual);
        Assert.AreEqual(tag.Name, visual.VisualTagName);
        Assert.AreSame(tag.Distance, visual.Distance);
        Assert.AreEqual(BuiltInTags.VisualPath, visual.VisualTagReference);
        CollectionAssert.AreEquivalent(profile.CustomTags.Where(t => t != tag).Select(t => "custom:" + t.Reference).ToArray(),
            visual.Distance!.References.ToArray());
        foreach (var definition in profile.CustomTags)
        {
            StringAssert.StartsWith(definition.Reference, "./rules/scripts/");
            Assert.AreEqual(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, definition.Reference)),
                definition.VisualScript ?? definition.Condition?.Script);
        }
    }

    [TestMethod]
    public void BuiltInTagsAreSharedByJsonScriptsVisualSortingAndOutlines()
    {
        var native = InventorySortApi.LoadRuleDirectory(Path.Combine(AppContext.BaseDirectory, "rules"));
        var material = new ItemInfo("stick", null, null, true, "tool", null, tags: new[] { " MATERIAL " });
        var tool = new ItemInfo("knife", null, null, true, "custom", null, tags: new[] { "tool" });
        var equipment = new ItemInfo("hat", null, null, true, "tool", " HAT ", tags: new[] { "material" });
        var other = new ItemInfo("trinket", null, null, true, "custom", null);
        var input = new[] { other, material, tool, equipment };
        var expected = new[] { equipment, tool, material, other };

        Assert.IsTrue(native.HasCustomTag(material, "材料"));
        Assert.IsFalse(native.HasCustomTag(material, "工具"));
        Assert.IsTrue(native.HasCustomTag(tool, "工具"));
        Assert.IsTrue(native.HasCustomTag(equipment, "装备"));
        CollectionAssert.AreEqual(expected, RuleSorter.Sort(input, native).ToArray());
        CollectionAssert.AreEqual(new[] { "equipment:hat", "tool:none", "material", "other" },
            expected.Select(item => OutlinePage.Value(item, native.Rules[1], native)).ToArray());

        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "0001.json"), """
                { "kind": "Group", "groups": [
                    { "name": "Gear", "match": { "CustomTag": ["装备"] } },
                    { "name": "Tools", "script": "function matches(item, context) { return context.group('工具'); }" },
                    { "name": "Materials", "match": { "CustomTag": ["材料"] } }
                ] }
                """);
            var grouped = InventorySortApi.LoadRuleDirectory(directory);
            CollectionAssert.AreEqual(expected, RuleSorter.Sort(input, grouped).ToArray());

            var defaults = ProfileStore.LoadWithDefaults(directory);
            var toolOverride = new CustomTag("工具", new[] { other.Id });
            var profile = new SortProfile(native.Rules, defaults.CustomTags.Select(tag => tag.Reference == BuiltInTags.ToolPath ? toolOverride : tag));
            var overriddenOrder = new[] { equipment, other, material, tool };
            CollectionAssert.AreEqual(overriddenOrder, RuleSorter.Sort(input, profile).ToArray());
            CollectionAssert.AreEqual(expected, RuleSorter.Sort(input, native).ToArray());
            ProfileStore.Save(directory, profile);
            var overridden = ProfileStore.LoadWithDefaults(directory);
            Assert.IsFalse(overridden.HasCustomTag(tool, "工具"));
            CollectionAssert.AreEqual(overriddenOrder, RuleSorter.Sort(input, overridden).ToArray());
            Assert.AreEqual("tool:none", OutlinePage.Value(other, overridden.Rules[1], overridden));
            Assert.IsFalse(File.Exists(Path.Combine(directory, "tags", "材料.json")));
            Assert.IsFalse(File.Exists(Path.Combine(directory, "tags", "装备.json")));
        });
    }

    [TestMethod]
    public void BundledVisualRuleCanBeAddedToAnExistingProfileAndSaved()
    {
        WithRuleDirectory(directory =>
        {
            var existing = new SortRule(RuleKind.IdCluster, descending: true, orderedValues: null, displayName: "Existing order");
            ProfileStore.Save(directory, new SortProfile(new[] { existing }));
            var candidates = ProfileStore.ReadRuleFiles(Path.Combine(AppContext.BaseDirectory, "rules"));
            var candidate = candidates.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
            var player = ProfileStore.LoadWithDefaults(directory);
            CollectionAssert.AreEqual(new[] { RuleKind.IdCluster }, player.Rules.Select(rule => rule.Kind).ToArray());

            ProfileStore.Save(directory, new SortProfile(new[] { candidate.WithDirection(true), player.Rules[0] }));
            var saved = ProfileStore.LoadWithDefaults(directory);
            CollectionAssert.AreEqual(new[] { RuleKind.VisualSimilarity, RuleKind.IdCluster }, saved.Rules.Select(rule => rule.Kind).ToArray());
            Assert.AreEqual(candidate.DisplayName, saved.Rules[0].DisplayName);
            Assert.IsTrue(saved.Rules[0].Descending);
            Assert.AreEqual(existing.DisplayName, saved.Rules[1].DisplayName);
            Assert.IsTrue(saved.Rules[1].Descending);
        });
    }

    [TestMethod]
    public void BundledRulesExposeOnlySupportedPresetsWithoutChangingStartupRules()
    {
        var active = InventorySortApi.CurrentProfile;
        string directory = Path.Combine(AppContext.BaseDirectory, "rules");
        var expected = new (string File, RuleKind Kind)[]
        {
            ("mod-name.json", RuleKind.ModName),
            ("visual-similarity.json", RuleKind.VisualSimilarity),
            ("item-id.json", RuleKind.Id),
            ("id-cluster.json", RuleKind.IdCluster),
            ("id-similarity.json", RuleKind.IdSimilarity),
        };
        AssertBundledFiles(directory, expected.Select(candidate => candidate.File).Append("enabled.json").Append("custom-names.json").Append("scripts/custom-names.json")
            .Concat(BuiltInTags.Definitions.Select(tag => "tags/defaults/" + Path.GetFileNameWithoutExtension(tag.Reference) + ".json"))
            .Concat(BuiltInTags.Definitions.Select(tag => "scripts/" + Path.GetFileName(tag.Reference))).ToArray());
        for (int i = 0; i < expected.Length; i++)
        {
            var (file, kind) = expected[i];
            var document = JObject.Parse(File.ReadAllText(Path.Combine(directory, file)));
            Assert.IsNull(document["order"], file);
            Assert.AreEqual(kind.ToString(), (string?)document["kind"], file);
            Assert.AreEqual("rule.name." + kind, (string?)document["name"], file);
        }

        var bundled = new SortProfile(ProfileStore.ReadRuleFiles(directory));
        CollectionAssert.AreEquivalent(expected.Select(candidate => candidate.Kind).ToArray(),
            bundled.Rules.Select(rule => rule.Kind).ToArray());
        Assert.IsTrue(bundled.Rules.All(rule => !rule.Descending && !string.IsNullOrWhiteSpace(rule.DisplayName)));
        var visual = bundled.Rules.Single(rule => rule.Kind == RuleKind.VisualSimilarity);
        Assert.AreEqual("rule.name.VisualSimilarity", visual.DisplayName);
        Assert.AreEqual(BuiltInTags.Visual, visual.VisualTagName);
        var shippedVisual = InventorySortApi.LoadRuleFile(Path.Combine(AppContext.BaseDirectory, "rules", "visual-similarity.json"));
        Assert.AreSame(shippedVisual.Distance, visual.Distance);
        Assert.IsNotNull(visual.Script);
        Assert.IsTrue(bundled.Rules.Where(rule => rule != visual).All(rule => rule.Script == null));
        Assert.AreSame(active, InventorySortApi.CurrentProfile);
    }

    private static void AssertBundledFiles(string directory, params string[] expected) =>
        CollectionAssert.AreEquivalent(expected, Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/')).ToArray());

    [TestMethod]
    public void ScriptedGroupsSortByCraftingQualitiesAndRoles()
    {
        ItemInfo Sample(string id, CraftingRole roles, params string[] qualities) =>
            new ItemInfo(id, null, null, true, null, null,
                craftingQualities: qualities.Select(name => new KeyValuePair<string, double>(name, 0)))
                .WithCraftingRoles(roles);
        var plain = Sample("plain", CraftingRole.Tool);
        var rag = Sample("rag", CraftingRole.Material, "rippable");
        var hammer = Sample("hammer", CraftingRole.Tool, "HAMMERING");
        var blade = Sample("blade", CraftingRole.Material, "Cutting");
        var both = Sample("both", CraftingRole.Material | CraftingRole.Tool, "cutting", "Hammering");
        var input = new[] { plain, rag, hammer, blade, both };

        RuleGroup ScriptedGroup(string name, string predicate) => new(name, DynamicTagCondition.FromJavaScript($$"""
            function matches(item) {
                const qualities = Object.keys(item.qualities).map(name => name.toLowerCase());
                return {{predicate}};
            }
            """));
        var byQuality = new SortRule(new[] {
            ScriptedGroup("Cutting and hammering", "qualities.includes('cutting') && qualities.includes('hammering')"),
            ScriptedGroup("Cutting", "qualities.includes('cutting')"),
            ScriptedGroup("Hammering", "qualities.includes('hammering')"),
            ScriptedGroup("Rippable", "qualities.includes('rippable')"),
        });
        var pureTools = new SortRule(new[] { ScriptedGroup("Pure tools",
            "(qualities.includes('cutting') || qualities.includes('hammering')) && item.roles.includes('tool') && !item.roles.includes('material')") });
        var pureMaterials = new SortRule(new[] { ScriptedGroup("Pure materials",
            "qualities.length > 0 && item.roles.includes('material') && !item.roles.includes('tool')") });

        void ExpectOrder(SortRule rule, params ItemInfo[] expected) =>
            CollectionAssert.AreEqual(expected, InventorySortApi.Sort(input, new SortProfile(new[] { rule })).ToArray());
        ExpectOrder(byQuality, both, blade, hammer, rag, plain);
        ExpectOrder(pureTools, hammer, plain, rag, blade, both);
        ExpectOrder(pureMaterials, rag, blade, plain, hammer, both);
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
    public void RuntimeRulesDistinguishEmptyItemsFromUnknownState()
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

        RuleGroup Match(RuleMatchField field, string value) => new($"{field}: {value}",
            new Dictionary<RuleMatchField, IReadOnlyList<string>> { [field] = new[] { value } });
        var rules = new[] {
            new SortRule(new[] { Match(RuleMatchField.HasAmmo, "true"), Match(RuleMatchField.HasAmmo, "false") }),
            new SortRule(new[] { Match(RuleMatchField.HasBattery, "true"), Match(RuleMatchField.HasBattery, "false") }),
            new SortRule(new[] { Match(RuleMatchField.Liquid, "water"), Match(RuleMatchField.HasLiquid, "true"), Match(RuleMatchField.HasLiquid, "false") }),
            new SortRule(RuleKind.AmmoRounds, descending: true),
            new SortRule(RuleKind.LiquidTotal, descending: true),
        };
        foreach (var rule in rules)
        {
            var sorted = InventorySortApi.Sort(new[] { unknown, empty, filled }, new SortProfile(new[] { rule }));
            CollectionAssert.AreEqual(new[] { filled, empty, unknown }, sorted.ToArray(), rule.Kind == RuleKind.Group
                ? rule.Groups[0].Name : rule.Kind.ToString());
        }
    }

    [TestMethod]
    [DataRow(RuleKind.AmmoRounds)]
    [DataRow(RuleKind.BatteryCharge)]
    [DataRow(RuleKind.LiquidTotal)]
    [DataRow(RuleKind.AmmoMaxRounds)]
    [DataRow(RuleKind.BatteryMaxCharge)]
    [DataRow(RuleKind.LiquidCapacity)]
    public void RuntimeNumericRulesSortKnownValuesDescendingThenUnknown(RuleKind kind)
    {
        var unknown = Item("unknown", null, null);
        var low = Item("low", null, null).WithRuntimeState(ammoRounds: 2, batteryCharge: 10, liquidTotal: 15,
            ammoMaxRounds: 5, batteryMaxCharge: 50, liquidCapacity: 60);
        var high = Item("high", null, null).WithRuntimeState(ammoRounds: 8, batteryCharge: 100, liquidTotal: 150,
            ammoMaxRounds: 10, batteryMaxCharge: 110, liquidCapacity: 160);
        var profile = new SortProfile(new[] { new SortRule(kind, descending: true) });
        CollectionAssert.AreEqual(new[] { high, low, unknown },
            InventorySortApi.Sort(new[] { unknown, low, high }, profile).ToArray());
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
    public void LiquidContentsRuleGroupsDifferentWaterTypesBeforeComparingIds()
    {
        var profile = new SortProfile(new[] { new SortRule(RuleKind.LiquidContents, descending: false) });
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
    [DataRow("{\"kind\":\"Unknown\"}")]
    [DataRow("{\"kind\":\"IdSimilarity\",\"orderedValues\":[\"machete\"]}")]
    public void InvalidRuleReportsItsPath(string json)
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            string invalid = Path.Combine(directory, "0001.json");
            File.WriteAllText(invalid, json);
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
            Assert.AreEqual("enabled.json", Path.GetFileName(Directory.GetFiles(directory, "*.json").Single()));
            var reloaded = ProfileStore.Load(directory);
            Assert.AreEqual(0, reloaded.Rules.Count);
            Assert.AreEqual("my_mod.blade", reloaded.CustomTags.Single().ItemIds.Single());
        });
    }

    [TestMethod]
    public void PlayerTagsWinOverShippedDefaults()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "defaults-" + Guid.NewGuid().ToString("N"));
        string rules = Path.Combine(root, "rules");
        string defaults = Path.Combine(rules, "tags", "defaults");
        Directory.CreateDirectory(defaults);
        try
        {
            File.WriteAllText(Path.Combine(defaults, "player.json"), "{\"name\":\"动态工具\",\"itemIds\":[\"from_default\"]}");
            File.WriteAllText(Path.Combine(rules, "tags", "player.json"), "{\"name\":\"动态工具\",\"itemIds\":[\"from_player\"]}");
            var merged = ProfileStore.LoadWithDefaults(rules);
            Assert.AreEqual("from_player", merged.CustomTags.Single(tag => tag.Name == "动态工具").ItemIds.Single());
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
            const string groupScript = "function matches(item, context) { return item.roles.includes('tool'); }";
            const string tagScript = "function matches(item, context) { return context.group('Tools'); }";
            var rule = new SortRule(new[] { new RuleGroup("Tools", new DynamicTagCondition(groupScript)) }, displayName: "Workshop");
            var profile = new SortProfile(new[] { rule }, new[]
            {
                new CustomTag("Tools", new[] { "machete" }),
                new CustomTag("Fluid", Array.Empty<string>(), new DynamicTagCondition(tagScript)),
            });
            ProfileStore.Save(directory, profile);

            string ruleFile = Path.Combine(directory, "workshop.json");
            string ruleJson = File.ReadAllText(ruleFile);
            Assert.IsFalse(ruleJson.Contains("\"script\"", StringComparison.Ordinal));
            string ruleScript = JObject.Parse(ruleJson)["groups"]![0]!["scriptFile"]!.Value<string>()!;
            string root = Directory.GetParent(directory)!.FullName;
            Assert.AreEqual("./rules/scripts/workshop-tools.js", ruleScript);
            Assert.AreEqual(groupScript, File.ReadAllText(Path.Combine(root, ruleScript)));

            string[] tagFiles = Directory.GetFiles(Path.Combine(directory, "tags"), "*.json");
            Assert.AreEqual(2, tagFiles.Length);
            Assert.IsFalse(File.Exists(Path.Combine(directory, "tags", "definitions.json")));
            var scriptTag = tagFiles.Select(File.ReadAllText).Select(JObject.Parse).Single(tag => tag["scriptFile"] != null);
            string tagScriptPath = scriptTag["scriptFile"]!.Value<string>()!;
            StringAssert.StartsWith(tagScriptPath, "./rules/scripts/");
            Assert.AreEqual(tagScript, File.ReadAllText(Path.Combine(root, tagScriptPath)));

            var reloaded = ProfileStore.Load(directory);
            Assert.AreEqual(groupScript, reloaded.Rules.Single().Groups.Single().Condition!.Script);
            Assert.AreEqual(tagScript, reloaded.CustomTags.Single(tag => tag.Name == "Fluid").Condition!.Script);
            Assert.AreEqual("machete", reloaded.CustomTags.Single(tag => tag.Name == "Tools").ItemIds.Single());
        });
    }

    [TestMethod]
    public void LegacyInlineScriptsRetireAndStaticIdsSurviveSaving()
    {
        WithRuleDirectory(directory =>
        {
            Directory.CreateDirectory(Path.Combine(directory, "tags"));
            File.WriteAllText(Path.Combine(directory, "0001.json"),
                "{\"kind\":\"Group\",\"groups\":[{\"name\":\"Old\",\"script\":\"return quality('cutting');\"}]}");
            File.WriteAllText(Path.Combine(directory, "tags", "definitions.json"),
                "{\"Tools\":[\"machete\"],\"Fluid\":{\"itemIds\":[\"bottle\"],\"script\":\"return tag('metal');\"}}");
            var profile = ProfileStore.Load(directory);
            Assert.AreEqual(0, profile.Rules.Count);
            Assert.AreEqual(2, profile.CustomTags.Count);

            ProfileStore.Save(directory, profile);
            Assert.IsFalse(File.Exists(Path.Combine(directory, "tags", "definitions.json")));
            Assert.IsTrue(File.Exists(Path.Combine(directory + ".bak", "tags", "definitions.json")));
            Assert.AreEqual(2, Directory.GetFiles(Path.Combine(directory, "tags"), "*.json").Length);
            var reloaded = ProfileStore.Load(directory);
            Assert.AreEqual(0, reloaded.Rules.Count);
            Assert.IsTrue(reloaded.CustomTags.All(tag => tag.Condition == null));
            Assert.AreEqual("bottle", reloaded.CustomTags.Single(tag => tag.Name == "Fluid").ItemIds.Single());
            Assert.AreEqual("machete", reloaded.CustomTags.Single(tag => tag.Name == "Tools").ItemIds.Single());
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
            Directory.CreateDirectory(Path.Combine(directory, "scripts"));
            File.WriteAllText(Path.Combine(directory, "scripts", "legacy.js"), "return true;");
            using var handle = CreateFile(directory, 0x80000000, 0x3, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            Assert.IsFalse(handle.IsInvalid, "Could not open the directory handle for the fallback check.");
            Assert.ThrowsExactly<IOException>(() => Directory.Move(directory, directory + "-locked"));
            ProfileStore.Save(directory + Path.DirectorySeparatorChar, new SortProfile(new[] { new SortRule(RuleKind.Name) }));
            Assert.AreEqual(RuleKind.Name, ProfileStore.Load(directory).Rules.Single().Kind);
            Assert.AreEqual(RuleKind.Category, ProfileStore.Load(directory + ".bak").Rules.Single().Kind);
            Assert.AreEqual("return true;", File.ReadAllText(Path.Combine(directory + ".bak", "scripts", "legacy.js")));
            Assert.IsTrue(File.Exists(Path.Combine(directory, "scripts", "legacy.js")));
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
