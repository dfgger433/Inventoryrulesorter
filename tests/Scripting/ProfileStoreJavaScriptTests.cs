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
        Assert.AreEqual(current, File.ReadAllText(currentFile));
        Assert.AreEqual(legacy, File.ReadAllText(legacyFile));
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "rule-candidates")));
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
        Write("tags/defaults/supplies.json", """{"name":"Supplies","itemIds":["kit"]}""");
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
        Assert.IsNull(ProfileStore.Load(Rules).CustomTags.Single(tag => tag.Name == "动态工具").Condition);
        foreach (string name in new[] { "动态工具", "Intentional", "Parts" })
            Write("tags/defaults/" + name + ".json", new JObject
            {
                ["name"] = name, ["script"] = "function matches(item, context) { return item.id === 'saw'; }"
            }.ToString());

        var upgraded = ProfileStore.LoadWithDefaults(Rules);
        var saw = new ItemInfo("saw", null, null, true, null, null);
        Assert.IsTrue(upgraded.HasCustomTag(saw, "动态工具"));
        Assert.IsFalse(upgraded.HasCustomTag(saw, "Intentional"));
        Assert.IsFalse(upgraded.HasCustomTag(saw, "Parts"));
        Assert.AreEqual("bolt", upgraded.CustomTags.Single(tag => tag.Name == "Parts").ItemIds.Single());
        Assert.AreEqual("return role('tool');", File.ReadAllText(Path.Combine(Rules, "scripts", "old.js")));
        ProfileStore.Save(Rules, upgraded);
        Assert.IsTrue(ProfileStore.Load(Rules).HasCustomTag(saw, "动态工具"));
        Assert.IsFalse(File.Exists(Path.Combine(Rules, "tags", "动态工具.json")));
    }

    [TestMethod]
    public void CustomRulePageOnlyRoundTripsSingleCustomTagMatchesAndVisualReferences()
    {
        Write("01.json", """{"kind":"Group","groups":[{"name":"Old","script":"function matches(item){return item.id==='old';}"}]}""");
        Write("02.json", """{"kind":"Group","groups":[{"name":"Game","match":{"Tag":["a"]}}]}""");
        Write("03.json", """{"kind":"Group","groups":[{"name":"Mixed","match":{"Tag":["a"],"CustomTag":["a"]}}]}""");
        Write("04.json", """{"kind":"Group","groups":[{"name":"Many","match":{"CustomTag":["a","b"]}}]}""");
        Write("05.json", """{"kind":"VisualSimilarity","script":"function score(distance){ return 1; }"}""");
        Write("06.json", """{"kind":"Group","groups":[{"name":"Preserved","match":{"CustomTag":["工具"]}}]}""");
        var original = ProfileStore.LoadWithDefaults(Rules);
        var editable = original.Rules.Single(TagRuleDraft.CanEdit);
        Assert.AreSame(original.Rules[5], editable);
        var second = TagRuleDraft.Group("材料", editable.Groups);
        var updated = TagRuleDraft.Build([second, editable.Groups[0]], original.CustomTags, true, "Reordered");
        var visual = TagRuleDraft.Build([TagRuleDraft.Group(BuiltInTags.Visual, [])], original.CustomTags, false, "Visual");
        Assert.IsTrue(TagRuleDraft.CanEdit(visual));
        Assert.AreEqual(RuleKind.VisualSimilarity, visual.Kind);
        ProfileStore.Save(Rules, new SortProfile(original.Rules.Take(5).Append(updated).Append(visual), original.CustomTags));
        var saved = ProfileStore.LoadWithDefaults(Rules);
        Assert.AreEqual(original.Rules[0].Groups.Single().Condition!.Script, saved.Rules[0].Groups.Single().Condition!.Script);
        Assert.AreEqual(original.Rules[4].Script, saved.Rules[4].Script);
        Assert.IsTrue(saved.Rules[1].Groups.Single().Match.ContainsKey(RuleMatchField.Tag));
        Assert.AreEqual("Preserved", saved.Rules[5].Groups[1].Name);
        Assert.IsTrue(saved.Rules[5].Descending);
        CollectionAssert.AreEqual(new[] { BuiltInTags.MaterialPath, BuiltInTags.ToolPath }, saved.Rules[5].Groups.Select(TagRuleDraft.Key).ToArray());
        Assert.AreEqual(BuiltInTags.Visual, saved.Rules[6].VisualTagName);
        Assert.AreEqual("old", RuleSorter.Sort(new[] { new ItemInfo("other", null, null, true, null, null),
            new ItemInfo("old", null, null, true, null, null) }, saved).First().Id);
    }

    [TestMethod]
    public void RenamedExternalTagsDriveBothVisualAndGroupRulesByPath()
    {
        string rule = Write("visual.json", """{"kind":"VisualSimilarity","customTag":"./scripts/visual-similarity.js"}""");
        Write("priority.json", """{"kind":"Group","groups":[{"name":"First","match":{"CustomTag":["./scripts/tool.js"]}}]}""");
        const string toolJson = """{"name":"Renamed","scriptFile":"./rules/scripts/tool.js"}""";
        string toolDefinition = Write("tags/defaults/tool.json", toolJson);
        Write("tags/defaults/visual.json", """{"name":"Layout","kind":"VisualSimilarity","scriptFile":"./rules/scripts/visual-similarity.js"}""");
        string tool = Write("scripts/tool.js", "function matches(item){return item.id==='chosen';}");
        const string script = "function classifyItem(item,context){return context.group('./scripts/tool.js')?'tool':'other';} function score(distance){return 0;}";
        Write("scripts/visual-similarity.js", script);
        var item = new ItemInfo("chosen", null, null, true, null, null);
        var profile = ProfileStore.LoadWithDefaults(Rules);
        Assert.AreEqual(script, InventorySortApi.LoadRuleFile(rule).Script);
        Assert.AreEqual(BuiltInTags.Definitions.Count, profile.CustomTags.Count);
        Assert.IsTrue(profile.HasCustomTag(item, "工具"));
        Assert.IsTrue(profile.HasCustomTag(item, "Renamed"));
        Assert.IsTrue(profile.MatchesGroup(item, profile.Rules.First().Groups.Single()));
        Assert.AreEqual("tool:none", OutlinePage.Value(item, profile.Rules.Last(), profile));
        ProfileStore.Save(Rules, profile);
        Assert.AreEqual(toolJson, File.ReadAllText(toolDefinition));
        Assert.AreEqual(0, Directory.GetFiles(Path.Combine(Rules, "tags"), "*.json").Length, "Saving priorities must not freeze the default scripts.");
        File.WriteAllText(tool, "function matches(item){return false;}");
        Assert.IsTrue(InventorySortApi.LoadRuleDirectory(Rules + ".bak").HasCustomTag(item, BuiltInTags.ToolPath));
        Assert.IsFalse(InventorySortApi.LoadRuleDirectory(Rules).HasCustomTag(item, BuiltInTags.ToolPath));
        var changed = ProfileStore.LoadWithDefaults(Rules);
        Assert.IsFalse(changed.HasCustomTag(item, BuiltInTags.ToolPath));
        Assert.AreEqual("other", OutlinePage.Value(item, changed.Rules.Last(), changed));
        Assert.IsTrue(profile.HasCustomTag(item, BuiltInTags.ToolPath));
        var edited = new CustomTag("Renamed", [item.Id], null, BuiltInTags.ToolPath);
        ProfileStore.Save(Rules, new SortProfile(changed.Rules, changed.CustomTags.Select(tag => tag.Reference == edited.Reference ? edited : tag)));
        var saved = ProfileStore.LoadWithDefaults(Rules);
        Assert.IsTrue(saved.HasCustomTag(item, BuiltInTags.ToolPath));
        Assert.AreEqual("tool:none", OutlinePage.Value(item, saved.Rules.Last(), saved));
        ProfileStore.Save(Rules, changed);
        Assert.AreEqual(toolJson, File.ReadAllText(toolDefinition));
        Assert.IsFalse(ProfileStore.LoadWithDefaults(Rules).HasCustomTag(item, BuiltInTags.ToolPath));
    }

    [TestMethod]
    public void SavedPlayerTagReferenceSurvivesAChangedDisplayName()
    {
        Write("tags/pinned.json", """{"name":"One","itemIds":["one"]}""");
        Write("priority.json", """{"kind":"Group","groups":[{"name":"First","match":{"CustomTag":["One"]}}]}""");
        ProfileStore.Save(Rules, ProfileStore.Load(Rules));
        Write("tags/pinned.json", """{"name":"Two","itemIds":["two"]}""");
        var profile = ProfileStore.Load(Rules);
        var group = profile.Rules.Single().Groups.Single();
        Assert.AreEqual("./rules/tags/pinned.json", TagRuleDraft.Key(group));
        Assert.IsTrue(profile.MatchesGroup(new ItemInfo("two", null, null, true, null, null), group));
    }

    [TestMethod]
    public void UpgradedProfileKeepsPlayerTagsThatShareNewStockLabels()
    {
        Write("tags/pinned.json", """{"name":"储物容器","itemIds":["one"]}""");
        Write("tags/personal-sort.json", """{"name":"默认排序","itemIds":["one"]}""");
        Write("priority.json", """{"order":1,"kind":"Group","groups":[{"name":"First","match":{"CustomTag":["储物容器"]}}]}""");
        Write("visual.json", """{"order":2,"kind":"VisualSimilarity","customTag":"./scripts/visual-similarity.js"}""");
        var item = new ItemInfo("one", null, null, true, null, null);
        var profile = ProfileStore.LoadWithDefaults(Rules);

        Verify(profile);
        ProfileStore.Save(Rules, profile);
        var saved = ProfileStore.LoadWithDefaults(Rules);
        Assert.AreEqual("./rules/tags/pinned.json", TagRuleDraft.Key(saved.Rules[0].Groups.Single()));
        Verify(saved);

        void Verify(SortProfile current)
        {
            Assert.IsTrue(current.HasCustomTag(item, "储物容器"));
            Assert.IsTrue(current.HasCustomTag(item, "默认排序"));
            Assert.IsFalse(current.HasCustomTag(item, BuiltInTags.ContainerPath));
            Assert.AreEqual(1, current.CustomTags.Count(tag => tag.Name == "储物容器"));
            Assert.AreEqual(1, current.CustomTags.Count(tag => tag.Name == BuiltInTags.Container));
            Assert.IsTrue(current.MatchesGroup(item, current.Rules[0].Groups.Single()));
            Assert.AreEqual(BuiltInTags.VisualPath, current.Rules[1].VisualTagReference);
        }
    }

    [TestMethod]
    [DataRow("./rules/scripts/../outside.js")]
    [DataRow("./rules/scripts/custom-names.json")]
    [DataRow("./scripts/../outside.js")]
    [DataRow("./rule-candidates/scripts/../../outside.js")]
    [DataRow("./rule-candidates/scripts/..\\..\\outside.js")]
    [DataRow("./rule-candidates/scripts/custom-names.json")]
    public void DefaultScriptPathsStayUnderThePluginScriptsDirectory(string path)
    {
        Write("outside.js", "function matches(item){return true;}");
        Write("tags/defaults/bad.json", new JObject { ["name"] = "Bad", ["scriptFile"] = path }.ToString());
        Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.LoadWithDefaults(Rules));
    }

    [TestMethod]
    public void SavingSharedScriptsPreservesCandidatesBuiltInsAndPreviousProfile()
    {
        string scripts = Directory.CreateDirectory(Path.Combine(Rules, "scripts")).FullName;
        string candidate = Path.Combine(scripts, "tool-2.js");
        File.WriteAllText(candidate, "// player candidate");
        const string first = "function score(distance){return 1;}";
        const string second = "function score(distance){return 2;}";
        void Save(string source)
        {
            var rule = SortRule.VisualSimilarity(source, false, "Tool");
            rule.SourcePath = ProfileStore.Load(Rules).Rules.FirstOrDefault()?.SourcePath;
            ProfileStore.Save(Rules, new SortProfile([rule]));
        }
        Save(first);
        Save(first);
        Save(second);
        Assert.IsFalse(File.Exists(Path.Combine(scripts, "tool.js")));
        Assert.AreEqual("// player candidate", File.ReadAllText(candidate));
        Assert.AreEqual(3, Directory.GetFiles(scripts, "*.js").Length);
        Assert.AreEqual(first, ProfileStore.Load(Rules + ".bak").Rules.Single().Script);
        Assert.AreEqual(second, InventorySortApi.LoadRuleFile(Path.Combine(Rules, "tool.json")).Script);
        Assert.IsTrue(Directory.Exists(Path.Combine(Rules, "scripts")));
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "scripts")));
    }

    [TestMethod]
    public void VisualTagsRequireMembershipDependenciesAndCannotBeUsedAsBooleans()
    {
        var broken = CustomTag.Visual("Layout", "function classifyItem(item,context){return context.group('missing')?'tool':'other';} function score(distance){return 0;}");
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => new SortProfile([], [broken])).Message, "missing");
        var group = new SortRule([TagRuleDraft.Group(BuiltInTags.Visual, [])]);
        Assert.ThrowsExactly<ArgumentException>(() => new SortProfile([group]));
        var predicate = new CustomTag("member", [], DynamicTagCondition.FromJavaScript("function matches(item,context){return context.group('视觉同类相邻');}"));
        Assert.ThrowsExactly<ArgumentException>(() => new SortProfile([], [predicate]));
    }

    [TestMethod]
    public void NamedVisualTagRebindsForSortingAndOutlinesWithoutChangingTheOriginalProfile()
    {
        Write("visual.json", """{"kind":"VisualSimilarity","customTag":" Layout "}""");
        Write("tags/layout.json", """
            {"kind":"VisualSimilarity","name":"layout","script":"function classifyItem(item,context){return context.group('A')?'tool':'other';} function score(distance){return 0;}"}
            """);
        Write("tags/a.json", """{"name":"A","itemIds":["a"]}""");
        var original = ProfileStore.Load(Rules);
        var a = new ItemInfo("a", null, null, true, null, null);
        var b = new ItemInfo("b", null, null, true, null, null);
        var replacement = CustomTag.Visual("Layout", "function classifyItem(item,context){return item.id==='b'?'tool':'other';} function score(distance){return 0;}");
        var updated = new SortProfile(original.Rules, [replacement]);
        Assert.AreSame(b, RuleSorter.Sort([a, b], updated).First());
        Assert.AreEqual("tool:none", OutlinePage.Value(b, updated.Rules.Single(), updated));
        Assert.AreSame(a, RuleSorter.Sort([b, a], original).First());
        Assert.AreEqual("other", OutlinePage.Value(b, original.Rules.Single(), original));
        ProfileStore.Save(Rules, updated);
        Assert.AreEqual(replacement.VisualScript, ProfileStore.Load(Rules).Rules.Single().Script);
    }

    [TestMethod]
    [DataRow("{\"kind\":\"VisualSimilarity\",\"customTag\":\" \"}")]
    [DataRow("{\"kind\":\"VisualSimilarity\",\"customTag\":5}")]
    [DataRow("{\"kind\":\"VisualSimilarity\",\"customTag\":\"missing\"}")]
    [DataRow("{\"kind\":\"VisualSimilarity\",\"customTag\":\"工具\"}")]
    [DataRow("{\"kind\":\"VisualSimilarity\",\"customTag\":\"视觉同类相邻\",\"script\":\"function score(distance){return 0;}\"}")]
    [DataRow("{\"kind\":\"VisualSimilarity\",\"customTag\":\"视觉同类相邻\",\"scriptFile\":\"x.js\"}")]
    [DataRow("{\"kind\":\"Name\",\"customTag\":\"视觉同类相邻\"}")]
    public void InvalidVisualTagReferenceFailsOnSingleFileAndDirectoryLoad(string json)
    {
        string path = Write("visual.json", json);
        Assert.ThrowsExactly<InvalidDataException>(() => ProfileStore.Load(Rules));
        Assert.ThrowsExactly<InvalidDataException>(() => InventorySortApi.LoadRuleFile(path));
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
        Assert.AreEqual(legacy, File.ReadAllText(Path.Combine(Rules, "scripts", "old-distance.js")));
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
