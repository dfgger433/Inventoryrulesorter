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
    public void SaveKeepsDefinitionNamesAndUsesOnlyManifestForReordering()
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
            string second = Path.Combine(path, legacyFile);
            Assert.IsNull(JObject.Parse(File.ReadAllText(first))["order"]);
            Assert.IsNull(JObject.Parse(File.ReadAllText(second))["order"]);
            string[] Enabled() => JObject.Parse(File.ReadAllText(Path.Combine(path, "enabled.json")))["enabled"]!.ToObject<string[]>()!;
            CollectionAssert.AreEqual(new[] { "z-first.json", legacyFile }, Enabled());
            Assert.IsTrue(File.Exists(Path.Combine(path + ".bak", legacyFile)));
            CollectionAssert.AreEqual(new[] { RuleKind.Weight, RuleKind.Name }, ProfileStore.Load(path).Rules.Select(rule => rule.Kind).ToArray());

            ProfileStore.Save(path, new SortProfile(profile.Rules.Reverse()));
            CollectionAssert.AreEqual(new[] { legacyFile, "z-first.json" }, Enabled());
            Assert.AreEqual(3, Directory.GetFiles(path).Length);
        });
    }

    [TestMethod]
    public void DisabledDefinitionsAndCatalogsSurviveSaveWithoutBeingLoaded()
    {
        InTemporaryDirectory(path =>
        {
            File.WriteAllText(Path.Combine(path, "enabled.json"), """{"enabled":["b.json","a.json"]}""");
            File.WriteAllText(Path.Combine(path, "a.json"), """{"kind":"Id","order":-1}""");
            File.WriteAllText(Path.Combine(path, "b.json"), """{"kind":"Name","order":99}""");
            File.WriteAllText(Path.Combine(path, "inactive.json"), "unfinished");
            File.WriteAllText(Path.Combine(path, "custom-names.json"), "translations");
            var profile = InventorySortApi.LoadRuleDirectory(path);
            CollectionAssert.AreEqual(new[] { RuleKind.Name, RuleKind.Id }, profile.Rules.Select(rule => rule.Kind).ToArray());
            int warnings = 0;
            Assert.AreEqual(2, ProfileStore.ReadRuleFiles(path, _ => warnings++).Count);
            Assert.AreEqual(1, warnings);
            ProfileStore.Save(path, SortProfile.Empty);
            Assert.AreEqual(0, ProfileStore.Load(path).Rules.Count);
            Assert.AreEqual("unfinished", File.ReadAllText(Path.Combine(path, "inactive.json")));
            Assert.AreEqual("translations", File.ReadAllText(Path.Combine(path, "custom-names.json")));
            Assert.AreEqual(2, ProfileStore.ReadRuleFiles(path, _ => { }).Count);
            ProfileStore.Save(path, new SortProfile([profile.Rules[1].WithDirection(true)]));
            Assert.IsTrue(ProfileStore.Load(path).Rules.Single().Descending);
            Assert.AreEqual(5, Directory.GetFiles(path).Length);
        });
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("not json")]
    [DataRow("""{"enabled":["missing.json"]}""")]
    [DataRow("""{"enabled":["enabled.json"]}""")]
    [DataRow("""{"enabled":["custom-names.json"]}""")]
    [DataRow("""{"enabled":["../other.json"]}""")]
    [DataRow("""{"enabled":["a.json","A.json"]}""")]
    [DataRow("""{"enabled":[null]}""")]
    public void InvalidManifestDoesNotFallBackToAllRules(string value)
    {
        InTemporaryDirectory(path =>
        {
            File.WriteAllText(Path.Combine(path, "a.json"), """{"kind":"Id"}""");
            File.WriteAllText(Path.Combine(path, "enabled.json"), value);
            var ex = Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.Load(path));
            StringAssert.Contains(ex.Message, "enabled.json");
        });
    }

    private static void InTemporaryDirectory(Action<string> action)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "InventoryRuleSorter-orders-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try { action(path); }
        finally
        {
            Directory.Delete(path, recursive: true);
            if (Directory.Exists(path + ".bak")) Directory.Delete(path + ".bak", recursive: true);
        }
    }
}
