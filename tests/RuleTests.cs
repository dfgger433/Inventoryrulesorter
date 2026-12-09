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
    public void ProfileRoundTripsAndRejectsUnknownSchema()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "irs-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "rules.json");
        try
        {
            Assert.AreSame(SortProfile.Default, ProfileStore.Load(path));
            var profile = new SortProfile(new[] { new SortRule(RuleKind.EquipmentSlot, true, new[] { "hat", "outertorso" }) });
            ProfileStore.Save(path, profile);
            ProfileStore.Save(path, profile);
            var rule = ProfileStore.Load(path).Rules.Single(x => x.Kind == RuleKind.EquipmentSlot);
            Assert.IsTrue(rule.Descending);
            CollectionAssert.AreEqual(new[] { "hat", "outertorso" }, rule.OrderedValues.ToArray());
            Assert.IsTrue(File.Exists(path + ".bak"));
            File.WriteAllText(path, "{\"version\":1,\"rules\":[{\"kind\":\"VanillaFirst\"},{\"kind\":\"EquipmentSlot\",\"descending\":true,\"orderedValues\":[\"hat\",\"outertorso\"]},{\"kind\":\"ModName\"}]}");
            var migrated = ProfileStore.Load(path);
            CollectionAssert.AreEqual(new[] { RuleKind.EquipmentSlot, RuleKind.ModName }, migrated.Rules.Select(x => x.Kind).ToArray());
            Assert.IsTrue(migrated.Rules[0].Descending);
            CollectionAssert.AreEqual(new[] { "hat", "outertorso" }, migrated.Rules[0].OrderedValues.ToArray());
            ProfileStore.Save(path, migrated);
            Assert.IsFalse(File.ReadAllText(path).Contains("VanillaFirst", StringComparison.Ordinal));
            File.WriteAllText(path, "{\"version\":9,\"rules\":[]}");
            Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.Load(path));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    private static ItemInfo Item(string id, string? category, string? slot, bool native = false) =>
        new(id, id, native ? "Casualties: Unknown" : "Example Mod", native, category, slot);
}
