using System;
using System.IO;
using System.Linq;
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
            InventorySortApi.Sort(input, SortProfile.Default).ToArray());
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
        WithRuleDirectory((directory, legacy) =>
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
            var updated = ProfileStore.LoadOrCreate(directory, legacy);
            CollectionAssert.AreEqual(new[] { RuleKind.Category, RuleKind.EquipmentSlot }, updated.Rules.Select(x => x.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { "medical", "tool" }, updated.Rules[0].OrderedValues.ToArray());
            Assert.IsTrue(updated.Rules[1].Descending);
            CollectionAssert.AreEqual(new[] { "hat", "outertorso" }, updated.Rules[1].OrderedValues.ToArray());

            ProfileStore.Save(directory, new SortProfile(Array.Empty<SortRule>()));
            Assert.AreEqual(0, ProfileStore.LoadOrCreate(directory, legacy).Rules.Count);
            Assert.AreEqual(2, Directory.GetFiles(directory + ".bak", "*.json").Length);
        });
    }

    [TestMethod]
    public void RuleNameUsesJsonThenFilenameAndSurvivesSave()
    {
        WithRuleDirectory((directory, legacy) =>
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "0001-name.json"), "{\"name\":\"医疗用品优先\",\"kind\":\"Category\",\"orderedValues\":[\"medical\"]}");
            File.WriteAllText(Path.Combine(directory, "0002-equipment.json"), "{\"kind\":\"EquipmentSlot\"}");
            File.WriteAllText(Path.Combine(directory, "0003-weight.json"), "{\"name\":\"  \",\"kind\":\"Weight\"}");

            var profile = ProfileStore.LoadOrCreate(directory, legacy);
            Assert.AreEqual(RuleKind.Category, profile.Rules[0].Kind);
            CollectionAssert.AreEqual(new[] { "医疗用品优先", "0002-equipment", "0003-weight" },
                profile.Rules.Select(rule => rule.DisplayName).ToArray());
            var input = new[] { Item("tool", "tool", null), Item("bandage", "medical", null) };
            Assert.AreEqual("bandage", InventorySortApi.Sort(input, profile)[0].Id);

            ProfileStore.Save(directory, profile);
            CollectionAssert.AreEquivalent(new[] { "0001.json", "0002.json", "0003.json" },
                Directory.GetFiles(directory).Select(Path.GetFileName).ToArray());
            var reloaded = ProfileStore.LoadOrCreate(directory, legacy);
            CollectionAssert.AreEqual(profile.Rules.Select(rule => rule.DisplayName).ToArray(),
                reloaded.Rules.Select(rule => rule.DisplayName).ToArray());
        });
    }

    [TestMethod]
    public void MissingRuleDirectorySeedsDefaultsAndRecoversAnInterruptedSave()
    {
        WithRuleDirectory((directory, legacy) =>
        {
            Assert.AreEqual(SortProfile.Default.Rules.Count, ProfileStore.LoadOrCreate(directory, legacy).Rules.Count);
            Directory.Move(directory, directory + ".bak");
            Assert.AreEqual(SortProfile.Default.Rules.Count, ProfileStore.LoadOrCreate(directory, legacy).Rules.Count);
            Assert.IsTrue(Directory.Exists(directory));
        });
    }

    [TestMethod]
    public void LegacyRulesMigrateOnceAndSkipStandaloneVanillaRule()
    {
        WithRuleDirectory((directory, legacy) =>
        {
            const string input = "{\"version\":1,\"rules\":[{\"kind\":\"VanillaFirst\"},{\"kind\":\"EquipmentSlot\",\"descending\":true,\"orderedValues\":[\"hat\",\"outertorso\"]},{\"kind\":\"ModName\"}]}";
            File.WriteAllText(legacy, input);
            var profile = ProfileStore.LoadOrCreate(directory, legacy);
            CollectionAssert.AreEqual(new[] { RuleKind.EquipmentSlot, RuleKind.ModName }, profile.Rules.Select(x => x.Kind).ToArray());
            Assert.IsTrue(profile.Rules[0].Descending);
            CollectionAssert.AreEqual(new[] { "hat", "outertorso" }, profile.Rules[0].OrderedValues.ToArray());
            Assert.AreEqual(input, File.ReadAllText(legacy));
            Assert.AreEqual(2, Directory.GetFiles(directory, "*.json").Length);

            File.WriteAllText(legacy, "{\"version\":9,\"rules\":[]}");
            Assert.AreEqual(2, ProfileStore.LoadOrCreate(directory, legacy).Rules.Count);
            string invalid = Path.Combine(directory, "0003-invalid.json");
            File.WriteAllText(invalid, "{\"kind\":\"Unknown\"}");
            var error = Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.LoadOrCreate(directory, legacy));
            StringAssert.Contains(error.Message, invalid);
        });
    }

    private static void WithRuleDirectory(Action<string, string> test)
    {
        string root = Path.Combine(AppContext.BaseDirectory, "irs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            test(Path.Combine(root, "rules"), Path.Combine(root, "legacy.json"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ItemInfo Item(string id, string? category, string? slot, bool native = false) =>
        new(id, id, native ? "Casualties: Unknown" : "Example Mod", native, category, slot);
}
