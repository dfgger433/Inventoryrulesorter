using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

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
        Assert.IsTrue(candidates.Rules.Any(rule => rule.Kind == RuleKind.Group && rule.Groups.Any(group => group.Match.ContainsKey(RuleMatchField.Quality))));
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

    private static ItemInfo Item(string id, string? category, string? slot, bool native = false) =>
        new(id, id, native ? "Casualties: Unknown" : "Example Mod", native, category, slot);
}
