using System;
using System.IO;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace SorterTests;

[TestClass]
public sealed class ProfileStoreJavaScriptTests
{
    private readonly string root = Path.Combine(AppContext.BaseDirectory, "inventory-js-" + Guid.NewGuid().ToString("N"));
    private string Rules => Path.Combine(root, "rules");

    [TestCleanup]
    public void RemoveTemporaryFiles()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private string Write(string relative, string content)
    {
        string path = Path.Combine(Rules, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [TestMethod]
    public void MixedRulesKeepJsonAndNewGroupsInOrderAcrossAllLoadPaths()
    {
        const string current = """
            // Return true for small tools.
            function isTool(id) {
                return id.startsWith('tool_');
            }

            function matches(item, context) {
                return isTool(item.id);
            }
            """ + "\n";
        const string legacy = "/* old body */ let hit = true; if (hit) { return group('missing'); } return false;";
        string legacyFile = Write("scripts/old.js", legacy);
        string currentFile = Write("scripts/tools.js", current);
        string onlyLegacy = Write("02.json", """
            {"kind":"Group","groups":[{"name":"Only","scriptFile":"scripts/old.js"}]}
            """);
        string mixed = Write("03.json", """
            {"kind":"Group","name":"Mixed","groups":[
              {"name":"First","match":{"Id":["first"]}},
              {"name":"Retired inline","script":"return true;"},
              {"name":"Tools","scriptFile":"scripts/tools.js"},
              {"name":"Retired file","scriptFile":"scripts/old.js"},
              {"name":"Last","match":{"Id":["last"]}}
            ]}
            """);
        Write("01.json", """{"kind":"Category","name":"Start"}""");
        Write("04.json", """{"kind":"Id","name":"End"}""");
        string originalJson = File.ReadAllText(mixed);

        var loaded = InventorySortApi.LoadRuleDirectory(Rules);
        var candidates = ProfileStore.ReadRuleFiles(Rules);
        var single = InventorySortApi.LoadRuleFile(mixed);
        string[] expected = { "Start", "Mixed", "End" };
        CollectionAssert.AreEqual(expected, loaded.Rules.Select(rule => rule.DisplayName).ToArray());
        CollectionAssert.AreEqual(expected, candidates.Select(rule => rule.DisplayName).ToArray());
        foreach (var rule in new[] { loaded.Rules[1], candidates[1], single })
        {
            CollectionAssert.AreEqual(new[] { "First", "Tools", "Last" }, rule.Groups.Select(group => group.Name).ToArray());
            Assert.AreEqual(current, rule.Groups[1].Condition!.Script);
        }
        string[] input = { "plain", "last", "tool_saw", "first" };
        CollectionAssert.AreEqual(new[] { "first", "tool_saw", "last", "plain" }, InventorySortApi.Sort(input,
            id => new ItemInfo(id, null, null, true, null, null), loaded).ToArray());
        var error = Assert.ThrowsExactly<InvalidDataException>(() => InventorySortApi.LoadRuleFile(onlyLegacy));
        StringAssert.Contains(error.Message, onlyLegacy);
        StringAssert.Contains(error.Message, "retired");
        Assert.AreEqual(legacy, File.ReadAllText(legacyFile));
        Assert.AreEqual(current, File.ReadAllText(currentFile));
        Assert.AreEqual(originalJson, File.ReadAllText(mixed));
        Assert.IsFalse(Directory.Exists(Rules + ".bak"));

        ProfileStore.Save(Rules, loaded);
        Assert.AreEqual(originalJson, File.ReadAllText(Path.Combine(Rules + ".bak", "03.json")));
        Assert.AreEqual(legacy, File.ReadAllText(Path.Combine(Rules + ".bak", "scripts", "old.js")));
        Assert.AreEqual(1, Directory.GetFiles(Rules, "*.js", SearchOption.AllDirectories).Length);
        Assert.AreEqual(current, ProfileStore.Load(Rules).Rules[1].Groups[1].Condition!.Script);
    }

    [TestMethod]
    public void RetiredTagsKeepStaticAndEmptyDefinitionsForReferencesAndDefaultOverrides()
    {
        Write("tags/definitions.json", """
            {"Static":["spare"],"Parts":{"itemIds":["bolt"],"script":"return true;"}}
            """);
        Write("tags/empty.json", """{"Empty":{"scriptFile":"scripts/graph.js"}}""");
        Write("scripts/graph.js", BlockGraphFile.Pack(BlockGraphFile.Starter(), "return true;"));
        Write("tags/selected.json", """
            {"name":"Selected","script":"function matches(item, context) { return context.group('Parts') || context.group('Empty') || context.group('Supplies'); }"}
            """);
        string defaults = Path.Combine(root, "default-tags");
        Directory.CreateDirectory(defaults);

        File.WriteAllText(Path.Combine(defaults, "supplies.json"), """{"name":"Supplies","itemIds":["kit"]}""");
        var profile = ProfileStore.LoadWithDefaults(Rules + Path.DirectorySeparatorChar);
        Assert.IsTrue(profile.HasCustomTag(new ItemInfo("kit", null, null, true, null, null), "Selected"));
        Assert.IsNull(profile.CustomTags.Single(tag => tag.Name == "Parts").Condition);
        var empty = profile.CustomTags.Single(tag => tag.Name == "Empty");
        Assert.IsNull(empty.Condition);
        Assert.AreEqual(0, empty.ItemIds.Count);
        Assert.IsTrue(profile.HasCustomTag(new ItemInfo("bolt", null, null, true, null, null), "Selected"));
        Assert.IsFalse(profile.HasCustomTag(new ItemInfo("default", null, null, true, null, null), "Selected"));
        Assert.AreEqual("spare", profile.CustomTags.Single(tag => tag.Name == "Static").ItemIds.Single());
    }

    [TestMethod]
    public void NewShippedDefaultReplacesOnlyAnEmptyRetiredPlayerDefinition()
    {
        Write("tags/copied-default.json", """{"name":"动态工具","scriptFile":"scripts/old.js"}""");
        Write("scripts/old.js", "return role('tool');");
        Write("tags/intentional.json", """{"name":"Intentional","itemIds":[]}""");
        Write("tags/parts.json", """{"name":"Parts","itemIds":["bolt"],"scriptFile":"scripts/old.js"}""");
        string defaults = Path.Combine(root, "default-tags");
        Directory.CreateDirectory(defaults);
        foreach (string name in new[] { "动态工具", "Intentional", "Parts" })
            File.WriteAllText(Path.Combine(defaults, name + ".json"), new JObject
            {
                ["name"] = name, ["script"] = "function matches(item, context) { return item.id === 'saw'; }"
            }.ToString());

        Assert.IsNull(ProfileStore.Load(Rules).CustomTags.Single(tag => tag.Name == "动态工具").Condition);
        var upgraded = ProfileStore.LoadWithDefaults(Rules);
        var saw = new ItemInfo("saw", null, null, true, null, null);
        Assert.IsTrue(upgraded.HasCustomTag(saw, "动态工具"));
        Assert.IsFalse(upgraded.HasCustomTag(saw, "Intentional"));
        Assert.IsFalse(upgraded.HasCustomTag(saw, "Parts"));
        Assert.AreEqual("bolt", upgraded.CustomTags.Single(tag => tag.Name == "Parts").ItemIds.Single());
        Assert.AreEqual("return role('tool');", File.ReadAllText(Path.Combine(Rules, "scripts", "old.js")));
        ProfileStore.Save(Rules, upgraded);
        Assert.IsTrue(ProfileStore.Load(Rules).HasCustomTag(saw, "动态工具"));
    }

    [TestMethod]
    public void OldDistanceBodiesAreRetiredAcrossDirectoryCandidateSingleFileAndSave()
    {
        const string legacy = "// V1\nreturn 2 * distance('Category');";
        Write("scripts/old-distance.js", legacy);
        string path = Write("01.json", """{"kind":"VisualSimilarity","scriptFile":"scripts/old-distance.js"}""");
        Write("02.json", """{"kind":"Count"}""");
        Assert.AreEqual(RuleKind.Count, ProfileStore.ReadRuleFiles(Rules).Single().Kind);
        Assert.AreEqual(RuleKind.Count, InventorySortApi.LoadRuleDirectory(Rules).Rules.Single().Kind);
        var error = Assert.ThrowsExactly<InvalidDataException>(() => InventorySortApi.LoadRuleFile(path));
        StringAssert.Contains(error.Message, path);
        StringAssert.Contains(error.Message, "retired");

        ProfileStore.Save(Rules, new SortProfile(new[] { SortRule.VisualSimilarity(legacy), new SortRule(RuleKind.Name) }));
        Assert.AreEqual(RuleKind.Name, InventorySortApi.LoadRuleDirectory(Rules).Rules.Single().Kind);
        Assert.AreEqual(0, Directory.GetFiles(Rules, "*.js", SearchOption.AllDirectories).Length);
        Assert.AreEqual(legacy, File.ReadAllText(Path.Combine(Rules + ".bak", "scripts", "old-distance.js")));
    }

    [TestMethod]
    public void InvalidScoreReportsTheExternalFileAndSourceLine()
    {
        Write("scripts/score.js", "function score(distance) {\n    return distance(;\n}");
        string path = Write("score.json", """{"kind":"VisualSimilarity","scriptFile":"scripts/score.js"}""");
        var error = Assert.ThrowsExactly<InvalidDataException>(() => InventorySortApi.LoadRuleFile(path));
        StringAssert.Contains(error.Message, path);
        StringAssert.Contains(error.Message, "scripts/score.js");
        StringAssert.Contains(error.Message, "line 2");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ModernSyntaxErrorsRemainVisibleEvenWithRetiredSiblings(bool external)
    {
        const string broken = "/* new rule */\nfunction matches(item, context) {\n  return item.id === ;\n}";
        var invalid = new JObject { ["name"] = "Broken", [external ? "scriptFile" : "script"] = external ? "scripts/broken.js" : broken };
        string path = Write("invalid.json", new JObject
        {
            ["kind"] = "Group",
            ["groups"] = new JArray(new JObject { ["name"] = "Old", ["script"] = "return true;" }, invalid)
        }.ToString());
        if (external) Write("scripts/broken.js", broken);

        var error = Assert.ThrowsExactly<InvalidDataException>(() => InventorySortApi.LoadRuleFile(path));
        StringAssert.Contains(error.Message, path);
        StringAssert.Contains(error.Message, "Broken");
        StringAssert.Contains(error.Message, "line 3");
        if (external) StringAssert.Contains(error.Message, "scripts/broken.js");
        Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.ReadRuleFiles(Rules));
        Assert.ThrowsExactly<InvalidDataException>(() => InventorySortApi.LoadRuleDirectory(Rules));
    }

    [TestMethod]
    [DataRow("/* comment */ { if (tag('A')) return true; } return false;", true)]
    [DataRow("const hit = tag('A'); return hit;", true)]
    [DataRow("function matches(item, context) { return true; }\n// @irs-graph-v1 Zg==", true)]
    [DataRow("function matches(item, context) { return true; }\nconst label = `Legacy example:\n// @irs-graph-v1 Zg==`;", false)]
    [DataRow("const helper = x => x; function matches(item, context) { return helper(true); }", false)]
    [DataRow("const matches = (item) => true;", false)]
    [DataRow("let enabled = true;", false)]
    [DataRow("function helper() { return true; }", false)]
    [DataRow("function matches(item, context) { return ;", false)]
    [DataRow("return (", false)]
    public void RetirementRequiresAnIdentifiableLegacyFormat(string source, bool retired) =>
        Assert.AreEqual(retired, LegacyRuleSource.IsRetired(source));
}
