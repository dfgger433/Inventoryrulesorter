using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Linq;

namespace InventoryRuleSorter.Tests;

[TestClass]
public sealed class RuleFileOrderingTests
{
    [TestMethod]
    public void ReadUsesExplicitPriorityThenLegacyFilenameOrder()
    {
        InTemporaryDirectory(path =>
        {
            File.WriteAllText(Path.Combine(path, "0001.json"), """{"kind":"Category"}""");
            File.WriteAllText(Path.Combine(path, "0002.json"), """{"kind":"EquipmentSlot"}""");
            File.WriteAllText(Path.Combine(path, "z-first.json"), """{"kind":"Count","order":-2147483648}""");
            File.WriteAllText(Path.Combine(path, "b-tied.json"), """{"kind":"Value","order":0}""");
            File.WriteAllText(Path.Combine(path, "a-tied.json"), """{"kind":"Weight","order":0}""");
            File.WriteAllText(Path.Combine(path, "c-final.json"), """{"kind":"Name","order":2147483647}""");

            CollectionAssert.AreEqual(new[] { RuleKind.Count, RuleKind.Weight, RuleKind.Value, RuleKind.Name, RuleKind.Category, RuleKind.EquipmentSlot },
                ProfileStore.Load(path).Rules.Select(rule => rule.Kind).ToArray());
        });
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("\"1\"")]
    [DataRow("1.0")]
    [DataRow("true")]
    [DataRow("2147483648")]
    [DataRow("-2147483649")]
    public void InvalidOrderIdentifiesTheRuleFile(string order)
    {
        InTemporaryDirectory(path =>
        {
            string file = Path.Combine(path, "invalid-order.json");
            File.WriteAllText(file, "{\"kind\":\"Name\",\"order\":" + order + "}");

            var error = Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.ReadRule(file));
            StringAssert.Contains(error.Message, file);
            StringAssert.Contains(error.Message, "order");
        });
    }

    [TestMethod]
    public void SaveMigratesNumericNamesAndKeepsPriorityThroughReordering()
    {
        InTemporaryDirectory(root =>
        {
            string path = Directory.CreateDirectory(Path.Combine(root, "rules")).FullName;
            const string legacyFile = "0001.json";
            File.WriteAllText(Path.Combine(path, legacyFile), """{"kind":"Name"}""");
            var legacy = ProfileStore.Load(path).Rules.Single();
            var profile = new SortProfile(new[] { new SortRule(RuleKind.Weight, descending: false, orderedValues: null, displayName: "Z:/First"), legacy });

            ProfileStore.Save(path, profile);
            string first = Path.Combine(path, "z-first.json");
            string second = Path.Combine(path, "name.json");
            Assert.AreEqual(1, (int?)JObject.Parse(File.ReadAllText(first))["order"]);
            Assert.AreEqual(2, (int?)JObject.Parse(File.ReadAllText(second))["order"]);
            Assert.IsFalse(File.Exists(Path.Combine(path, legacyFile)));
            Assert.IsTrue(File.Exists(Path.Combine(path + ".bak", legacyFile)));
            CollectionAssert.AreEqual(new[] { RuleKind.Weight, RuleKind.Name }, ProfileStore.Load(path).Rules.Select(rule => rule.Kind).ToArray());

            ProfileStore.Save(path, new SortProfile(profile.Rules.Reverse()));
            Assert.AreEqual(2, (int?)JObject.Parse(File.ReadAllText(first))["order"]);
            Assert.AreEqual(1, (int?)JObject.Parse(File.ReadAllText(second))["order"]);
        });
    }

    private static void InTemporaryDirectory(Action<string> action)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "InventoryRuleSorter-orders-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try { action(path); }
        finally { Directory.Delete(path, recursive: true); }
    }
}
