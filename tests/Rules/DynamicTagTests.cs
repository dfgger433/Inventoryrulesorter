using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Contracts for applying script-defined custom tags in sorting profiles.</summary>
[TestClass]
public sealed class DynamicTagTests
{
    /// <summary>Tool and material tags require the configured qualities and exclude dual-use items.</summary>
    [TestMethod]
    public void RecipeRolesAndQualitiesSeparateToolsFromMaterials()
    {
        var tools = Dynamic("Tools", """
            const useful = quality("cutting") || quality("hammering");
            if (role("material")) { return false; }
            else { return role("tool") && useful; }
            """);
        var materials = Dynamic("Materials", "return hasQuality() && role('material') && !role('tool');");
        var profile = new SortProfile(new[] { Prioritize("Tools", "Materials") }, new[] { tools, materials });
        var dualUse = Item("dual", CraftingRole.Tool | CraftingRole.Material, "cutting");
        var plainMaterial = Item("plain", CraftingRole.Material);
        var otherTool = Item("torch", CraftingRole.Tool, "welding");
        var material = Item("stock", CraftingRole.Material, "welding");
        var hammer = Item("hammer", CraftingRole.Tool, "hammering");
        var noRole = Item("spare", CraftingRole.None, "cutting");
        var knife = Item("knife", CraftingRole.Tool, "cutting");
        var input = new[] { dualUse, plainMaterial, otherTool, material, hammer, noRole, knife };

        CollectionAssert.AreEqual(new[] { hammer, knife, material, dualUse, plainMaterial, otherTool, noRole },
            InventorySortApi.Sort(input, profile).ToArray());
    }

    /// <summary>An explicit ID wins even when the item's script result is false.</summary>
    [TestMethod]
    public void StaticMemberOverridesScriptForThatExactId()
    {
        var tag = Dynamic("Tools", "return role('tool') && !role('material');", "knife");
        var profile = new SortProfile(new[] { Prioritize("Tools") }, new[] { tag });
        var similar = Item("knife_part", CraftingRole.Material);
        var explicitMember = Item("KNIFE", CraftingRole.Material);
        var dynamicMember = Item("hammer", CraftingRole.Tool);

        CollectionAssert.AreEqual(new[] { explicitMember, dynamicMember, similar },
            InventorySortApi.Sort(new[] { similar, explicitMember, dynamicMember }, profile).ToArray());
    }

    /// <summary>A union of two referenced tags excludes members of a third from either branch.</summary>
    [TestMethod]
    public void CustomTagUnionExcludesBFromBothAAndC()
    {
        var selected = Dynamic("Selected", "return (group('A') || group('C')) && !group('B');");
        var profile = new SortProfile(new[] { Prioritize("Selected") }, new[] {
            selected, new CustomTag("A", new[] { "a", "ab", "ac" }),
            new CustomTag("B", new[] { "ab", "bc" }), new CustomTag("C", new[] { "c", "bc", "ac" })
        });
        string[] input = { "neither", "ab", "bc", "c", "ac", "a" };

        CollectionAssert.AreEqual(new[] { "c", "ac", "a", "neither", "ab", "bc" },
            InventorySortApi.Sort(input, id => Item(id), profile).ToArray());
    }

    /// <summary>A named rule contributes membership from each group and survives saving and loading.</summary>
    [TestMethod]
    public void NamedRuleReferenceAndDynamicFiltersSurviveRoundTrip()
    {
        const string subgroupScript = """
            function matches(item, context) {
                return 'hammering' in item.qualities || context.group('Spare parts');
            }
            """;
        var eligible = new SortRule(new[] { Group("Blades", RuleMatchField.Quality, "cutting"),
            new RuleGroup("Hammers", new DynamicTagCondition(subgroupScript)) }, displayName: "Workshop");
        const string script = """
            function matches(item, context) {
                return context.rule('Workshop') && item.roles.includes('tool') && !context.group('Blocked');
            }
            """;
        var selected = Dynamic("Selected", script, "manual");
        var profile = new SortProfile(new[] { Prioritize("Selected"), eligible }, new[] {
            selected, new CustomTag("Blocked", new[] { "banned_blade" }), new CustomTag("Spare parts", new[] { "spare" }) });
        var plain = Item("plain", CraftingRole.Tool);
        var manual = Item("manual");
        var banned = Item("banned_blade", CraftingRole.Tool, "cutting");
        var material = Item("stock", CraftingRole.Material, "hammering");
        var hammer = Item("hammer", CraftingRole.Tool, "hammering");
        var blade = Item("blade", CraftingRole.Tool, "cutting");
        var spare = Item("spare", CraftingRole.Tool);
        var input = new[] { plain, banned, material, manual, hammer, spare, blade };
        var expected = new[] { blade, hammer, spare, manual, banned, material, plain };

        CollectionAssert.AreEqual(expected, InventorySortApi.Sort(input, profile).ToArray());
        var temp = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "dynamic-tags-" + Guid.NewGuid().ToString("N")));
        try
        {
            var directory = Path.Combine(temp.FullName, "rules");
            ProfileStore.Save(directory, profile);
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "workshop.json")));
            var savedGroup = json.RootElement.GetProperty("groups")[1];
            Assert.AreEqual("Hammers", savedGroup.GetProperty("name").GetString());
            string scriptPath = savedGroup.GetProperty("scriptFile").GetString()!;
            Assert.AreEqual("./rules/scripts/workshop-hammers.js", scriptPath);
            Assert.AreEqual(subgroupScript, File.ReadAllText(Path.Combine(temp.FullName, scriptPath)));
            Assert.IsFalse(savedGroup.TryGetProperty("script", out _));
            Assert.IsFalse(savedGroup.TryGetProperty("match", out _));
            var reloaded = InventorySortApi.LoadRuleDirectory(directory);
            Assert.AreEqual(script, reloaded.CustomTags.Single(tag => tag.Name == "Selected").Condition?.Script);
            CollectionAssert.AreEqual(expected, InventorySortApi.Sort(input, reloaded).ToArray());
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    /// <summary>Concurrent comparisons and profile changes keep per-snapshot roles isolated.</summary>
    [TestMethod]
    public void ConcurrentComparisonsRespectItemSnapshotAndProfile()
    {
        var rule = Prioritize("Selected");
        var tools = RuleSorter.CreateComparer(new SortProfile(new[] { rule }, new[] { Dynamic("Selected", "return role('tool');") }));
        var materials = RuleSorter.CreateComparer(new SortProfile(new[] { rule }, new[] { Dynamic("Selected", "return role('material');") }));
        var unknown = Item("shared");
        var tool = unknown.WithCraftingRoles(CraftingRole.Tool);
        var material = unknown.WithCraftingRoles(CraftingRole.Material);
        var other = Item("other", CraftingRole.None);

        Assert.AreEqual(0, tools.Compare(unknown, other));
        Parallel.For(0, 128, _ => {
            Assert.IsTrue(tools.Compare(tool, material) < 0);
            Assert.IsTrue(materials.Compare(tool, material) > 0);
            Assert.IsTrue(tools.Compare(material, tool) > 0);
            Assert.AreEqual(0, tools.Compare(unknown, other));
        });
    }

    /// <summary>References to a single subgroup respect live state even for identical item IDs.</summary>
    [TestMethod]
    public void ReferencedSubgroupCacheDoesNotMergeLiveSnapshots()
    {
        var states = new SortRule(new[] { Group("Empty", RuleMatchField.HasAmmo, "false"),
            new RuleGroup("Loaded", new DynamicTagCondition("return matches('HasAmmo', 'true');")) }, displayName: "State");
        var tag = Dynamic("Ready", "return ruleGroup('State', 'Loaded');");
        var comparer = RuleSorter.CreateComparer(new SortProfile(new[] { Prioritize("Ready"), states }, new[] { tag }));
        var item = Item("magazine");
        var empty = item.WithRuntimeState(ammoRounds: 0);
        var loaded = item.WithRuntimeState(ammoRounds: 4);

        Parallel.For(0, 128, _ => {
            Assert.IsTrue(comparer.Compare(loaded, empty) < 0);
            Assert.IsTrue(comparer.Compare(empty, loaded) > 0);
        });
    }

    /// <summary>Validation reports a cycle across tag definitions and a referenced group rule.</summary>
    /// <param name="scripted">Whether the back reference comes from a group script or a match field.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ProfileRejectsIndirectTagAndRuleCycle(bool scripted)
    {
        var members = scripted ? new RuleGroup("Members", new DynamicTagCondition("return true || group('First');"))
            : Group("Members", RuleMatchField.CustomTag, "First");
        var rule = new SortRule(new[] { members }, displayName: "Workshop");
        var first = Dynamic("First", "return group('Second');");
        var second = Dynamic("Second", "if (role('tool')) { return true; } else { return rule('Workshop'); }");

        var error = Assert.ThrowsExactly<ArgumentException>(() => new SortProfile(new[] { rule }, new[] { first, second }));
        StringAssert.Contains(error.Message, "First");
        StringAssert.Contains(error.Message, "Second");
        StringAssert.Contains(error.Message, "Workshop");
    }

    /// <summary>Validation checks missing references even in unexecuted branches or short-circuit operands.</summary>
    /// <param name="script">A script referencing an undefined tag or named group rule.</param>
    [TestMethod]
    [DataRow("return true || group('MissingTarget');")]
    [DataRow("if (false) { return rule('MissingTarget'); } else { return true; }")]
    public void MissingReferenceIsReportedRegardlessOfControlFlow(string script)
    {
        var tag = Dynamic("Selected", script);

        var error = Assert.ThrowsExactly<ArgumentException>(() => new SortProfile(new[] { Prioritize("Selected") }, new[] { tag }));
        StringAssert.Contains(error.Message, "MissingTarget");
    }

    private static CustomTag Dynamic(string name, string script, params string[] ids) =>
        new(name, ids, new DynamicTagCondition(script));

    private static ItemInfo Item(string id, CraftingRole? roles = null, params string[] qualities) =>
        new ItemInfo(id, id, null, true, null, null,
            craftingQualities: qualities.Select(name => new KeyValuePair<string, double>(name, 1))).WithCraftingRoles(roles);

    private static SortRule Prioritize(params string[] tagNames) =>
        new(tagNames.Select(name => Group(name, RuleMatchField.CustomTag, name)), displayName: "Tag priority");

    private static RuleGroup Group(string name, RuleMatchField field, string value) =>
        new(name, new Dictionary<RuleMatchField, IReadOnlyList<string>> { [field] = new[] { value } });
}
