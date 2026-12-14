using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace InventoryRuleSorter.Tests;

/// <summary>Checks loose language files, built-in fallback and display-only name resolution.</summary>
[TestClass]
public sealed class SorterTextTests
{
    private static readonly string Root = AppContext.BaseDirectory;

    /// <summary>Each domain ships matching keys, including all built-in rule and tag labels.</summary>
    [TestMethod]
    public void ShippedCatalogsAreCompleteAndUseMatchingPlaceholders()
    {
        var text = new SorterText(Root, "auto", "简体中文", message => Assert.Fail(message));
        foreach (string section in new[] { "", "tags", "rules" })
        {
            JObject Read(string id) => JObject.Parse(File.ReadAllText(Path.Combine(Root, "Lang", section, id + ".json")));
            var en = Read("en_us");
            var zh = Read("zh_cn");
            CollectionAssert.AreEquivalent(en.Properties().Select(p => p.Name).ToArray(), zh.Properties().Select(p => p.Name).ToArray());
            foreach (var entry in en.Properties())
            {
                Assert.IsFalse(Regex.IsMatch(entry.Value.ToString(), @"[\u3400-\u9fff]"), entry.Name);
                string[] Placeholders(JToken token) => Regex.Matches(token.ToString(), @"\{[0-9]+\}").Select(m => m.Value).ToArray();
                CollectionAssert.AreEquivalent(Placeholders(entry.Value), Placeholders(zh[entry.Name]!), entry.Name);
                Assert.AreEqual(string.Format(zh[entry.Name]!.ToString(), "a", "b", "c"), text.Get(entry.Name, "a", "b", "c"), entry.Name);
            }
        }
        foreach (var kind in Enum.GetValues<RuleKind>())
        {
            Assert.AreNotEqual("rule.name." + kind, text.Get("rule.name." + kind));
            Assert.AreNotEqual(text.Get("rule.description.default"), text.RuleDescription(kind), kind.ToString());
        }
        foreach (var tag in BuiltInTags.Definitions)
        {
            string key = "tag.name." + Path.GetFileNameWithoutExtension(tag.Reference);
            Assert.AreNotEqual(key, text.Get(key));
            Assert.AreEqual(text.Get(key), text.TagName(tag));
            Assert.AreNotEqual(text.TagName(tag), text.TagHint(tag), key);
        }
    }

    /// <summary>Catch keys that are absent from both languages, not just mismatches between catalogs.</summary>
    [TestMethod]
    public void LiteralEditorAndDiagnosticKeysArePresentInEveryShippedLanguage()
    {
        var references = new Regex("\"((?:common|editor|language|priority|style|preview|debug|backpack|container|rule|tag|key)\\.[a-zA-Z0-9.-]+)\"");
        var keys = Directory.EnumerateFiles(Path.Combine(Root, "locale-check"), "*.cs")
            .SelectMany(path => references.Matches(File.ReadAllText(path)).Select(m => m.Groups[1].Value))
            .Where(key => !key.EndsWith('.') && !key.EndsWith(".js", StringComparison.Ordinal)).Distinct().ToArray();
        CollectionAssert.Contains(keys, "priority.addValue");
        CollectionAssert.Contains(keys, "tag.syntaxAt");
        foreach (string locale in new[] { "en_us", "zh_cn" })
        {
            var shipped = Directory.EnumerateFiles(Path.Combine(Root, "Lang"), locale + ".json", SearchOption.AllDirectories)
                .SelectMany(path => JObject.Parse(File.ReadAllText(path)).Properties().Select(p => p.Name)).ToHashSet();
            CollectionAssert.IsSubsetOf(keys, shipped.ToArray(), $"{locale}: {string.Join(", ", keys.Except(shipped))}");
        }
    }

    /// <summary>Opening the default profile should not expose script paths or internal names as labels.</summary>
    [TestMethod]
    public void DetailsHintsAndGroupsFollowTheCurrentLanguageWithoutChangingReferences()
    {
        var text = new SorterText(Root, "auto", "zh-Hans-CN");
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(Root, "rules"));
        var visual = profile.Rules.Single(r => r.Kind == RuleKind.VisualSimilarity);
        var tags = profile.CustomTags.ToList();
        var group = TagRuleDraft.Group(BuiltInTags.ToolPath, [], BuiltInTags.Tool);
        var tool = tags.Single(tag => tag.Reference == BuiltInTags.ToolPath);
        StringAssert.Contains(text.RuleDetails(visual, tags), "自定义标签：默认排序");
        StringAssert.Contains(text.RuleDetails(visual, tags), text.RuleDescription(visual.Kind));
        Assert.IsFalse(text.RuleDetails(visual, tags).Contains("./scripts/"));
        Assert.AreEqual("工具", text.GroupName(group, tags));
        StringAssert.Contains(text.TagHint(tool), "工具：");
        text.FollowGame("English");
        Assert.AreEqual("Tools", text.GroupName(group, tags));
        StringAssert.Contains(text.TagHint(tool), "Tools:");
        StringAssert.Contains(text.RuleDetails(visual, tags), "Custom tag: Default sorting");
        Assert.AreEqual(BuiltInTags.ToolPath, TagRuleDraft.Key(group));
        Assert.AreEqual(BuiltInTags.VisualPath, visual.VisualTagReference);
        Assert.AreEqual("Custom tag: Mine", text.RuleDetails(SortRule.FromVisualTag("Mine", false, "Test"),
            [CustomTag.Visual("Mine", "function score(distance) { return 1; }")]));
    }

    /// <summary>A previously generated default entry cannot mask a stable name after changing rule type.</summary>
    [TestMethod]
    public void ChangedRuleKindKeepsTheOriginalTranslatableName()
    {
        using var files = new LanguageFiles();
        files.Put("rules/zh_cn.json", """{"rule.name.VisualSimilarity":"默认排序","rule.group.My group":"我的分组"}""");
        var text = new SorterText(files.Root, "zh_cn", null);
        var rule = new SortRule([TagRuleDraft.Group(BuiltInTags.ToolPath, [], "My group")], false, "rule.name.VisualSimilarity");
        var profile = new SortProfile([rule]);
        text.RegisterNames(profile, []);
        text.Reload("zh_cn");
        Assert.AreEqual("默认排序", text.RuleName(rule));
        Assert.AreEqual("我的分组", text.GroupName(rule.Groups[0], []));
        text.Select("en_us");
        Assert.AreEqual("Default sorting", text.RuleName(rule));
        Assert.AreEqual("My group", text.GroupName(rule.Groups[0], []));
        Assert.AreEqual("rule.name.VisualSimilarity", rule.DisplayName);
    }

    /// <summary>Only display text changes; ranking values remain the exact machine-readable IDs.</summary>
    [TestMethod]
    public void RankedValuesAndPreviewUseTheSameLabelsAndSaveOriginalIds()
    {
        using var files = new LanguageFiles();
        var text = new SorterText(Root, "zh_cn", null);
        var item = new ItemInfo("id", "Item", "Unknown source", false, "TOOL", "hands", modId: "unknown");
        Assert.AreEqual("未知来源  /  工具  /  手部", text.PreviewDetails(item));
        Assert.AreEqual("Third Party", text.ValueName(RuleKind.ModName, "example.mod", "Third Party"));
        Assert.AreEqual("NewSlot", text.ValueName(RuleKind.EquipmentSlot, "NewSlot"));
        var rule = new SortRule(RuleKind.Category, false, [item.Category, "special"]);
        text.Select("en_us");
        Assert.AreEqual("Unknown source  /  Tools  /  Hands", text.PreviewDetails(item));
        string directory = Path.Combine(files.Root, "rules");
        ProfileStore.Save(directory, new SortProfile([rule]));
        CollectionAssert.AreEqual(new[] { "TOOL", "special" }, ProfileStore.Load(directory).Rules.Single().OrderedValues.ToArray());
    }

    /// <summary>Keyboard and device bindings use the same names on the button and in its tooltip.</summary>
    [TestMethod]
    public void KeyLabelsRespectLocaleAndPreservePrintableSymbols()
    {
        var text = new SorterText(Root, "zh_cn", null);
        Assert.AreEqual("无", text.KeyName(KeyCode.None));
        Assert.AreEqual("整理 [左 Ctrl]", text.Get("container.sortKey", text.KeyName(KeyCode.LeftControl)));
        Assert.AreEqual("小键盘 +", text.KeyName(KeyCode.KeypadPlus));
        Assert.AreEqual("小键盘 回车键", text.KeyName(KeyCode.KeypadEnter));
        Assert.AreEqual("鼠标左键", text.KeyName(KeyCode.Mouse0));
        Assert.AreEqual("手柄 3 按键 1", text.KeyName(KeyCode.Joystick3Button1));
        Assert.AreEqual("5", text.KeyName(KeyCode.Alpha5));
        Assert.AreEqual("[", text.KeyName(KeyCode.LeftBracket));
        Assert.AreEqual("G", text.KeyName(KeyCode.G));
        Assert.AreEqual("F8", text.KeyName(KeyCode.F8));
        text.Select("en_us");
        Assert.AreEqual("Sort [Left Ctrl]", text.Get("container.sortKey", text.KeyName(KeyCode.LeftControl)));
    }

    /// <summary>Third-party language files can name new values and styles without modifying assets.</summary>
    [TestMethod]
    public void ExternalLanguageCanTranslateModsStylesKeysAndTagHints()
    {
        using var files = new LanguageFiles();
        files.Put("fr.json", """{"style.pack.default":"Clair","key.Space":"Espace"}""");
        files.Put("rules/fr.json", """{"rule.value.ModName.mod.id":"Mon mod"}""");
        files.Put("tags/fr.json", """{"tag.name.tool":"Outils","tag.description.tool":"Objets utiles."}""");
        var text = new SorterText(files.Root, "fr", null, message => Assert.Fail(message));
        Assert.AreEqual("Clair", text.StyleName(new MaterialScreen.Style("default", "Light", new())));
        Assert.AreEqual("Noir", text.StyleName(new MaterialScreen.Style("my_pack", "Dark", new() { ["fr"] = "Noir" })));
        Assert.AreEqual("Espace", text.KeyName(KeyCode.Space));
        Assert.AreEqual("Mon mod", text.ValueName(RuleKind.ModName, "Mod.Id", "My mod"));
        Assert.AreEqual("Outils: Objets utiles.", text.TagHint(BuiltInTags.Find(BuiltInTags.ToolPath)!));
    }

    /// <summary>The same validation exception can be rendered in either language with its source location.</summary>
    [TestMethod]
    public void ScriptAndProfileDiagnosticsKeepUsefulDetailsInBothLanguages()
    {
        var text = new SorterText(Root, "zh_cn", null);
        var bad = Assert.ThrowsExactly<ArgumentException>(() => DynamicTagCondition.FromJavaScript("function matches(item) {\nreturn (; }"));
        var noScore = Assert.ThrowsExactly<FormatException>(() => SimilarityScript.Compile("function other() {}"));
        StringAssert.Contains(text.Diagnostic(bad, "tag.invalidScript"), "第 2 行第 9 列");
        StringAssert.Contains(text.Diagnostic(noScore, "tag.invalidScript"), "声明函数 score(distance)");
        CustomTag ReferTo(string name) => new("Example", [], DynamicTagCondition.FromJavaScript(
            "function matches(item, context) { return context.group('" + name + "'); }"));
        var cycle = Assert.ThrowsExactly<ArgumentException>(() => new SortProfile([], [ReferTo("Example")]));
        var unknown = Assert.ThrowsExactly<ArgumentException>(() => new SortProfile([], [ReferTo("Missing")]));
        StringAssert.Contains(text.Diagnostic(cycle, "editor.invalidProfile"), "循环引用");
        StringAssert.Contains(text.Diagnostic(unknown, "editor.invalidProfile"), "找不到标签“Missing”");
        text.Select("en_us");
        StringAssert.Contains(text.Diagnostic(bad, "tag.invalidScript"), "line 2, column 9");
        StringAssert.Contains(text.Diagnostic(cycle, "editor.invalidProfile"), "Circular reference");
        StringAssert.Contains(text.Diagnostic(unknown, "editor.invalidProfile"), "No tag matches");
    }

    /// <summary>A new locale can be selected by file ID or game name and reloaded without code changes.</summary>
    [TestMethod]
    public void NewLocaleIsDiscoveredAcrossIndependentFilesAndTracksGameChanges()
    {
        using var files = new LanguageFiles();
        files.Put("fr-FR.json", """{"language.name":"Français","language.aliases":"fr, French, French (France)","common.save":"Valider"}""");
        files.Put("rules/fr_fr.json", """{"rule.name.ModName":"Provenance","rule.custom.Id.My list":"Ma liste"}""");
        files.Put("tags/fr_fr.json", """{"tag.name.tool":"Outils","tag.custom.Home":"Maison"}""");
        var text = new SorterText(files.Root, "auto", "FR-fr.json");
        CollectionAssert.AreEqual(new[] { "auto", "en_us", "fr_fr" }, text.Choices.ToArray());
        Assert.AreEqual("Français", text.LanguageName("fr_fr"));
        Assert.AreEqual("Valider", text.Get("common.save"));
        Assert.AreEqual("Provenance", text.RuleName(new SortRule(RuleKind.ModName, false, null, "来源模组")));
        Assert.AreEqual("Ma liste", text.RuleName(new SortRule(RuleKind.Id, false, null, "My list")));
        Assert.AreEqual("Maison", text.TagName(new CustomTag("Home", [])));
        Assert.AreEqual("Outils", text.TagName(BuiltInTags.Find(BuiltInTags.ToolPath)!));
        Assert.AreEqual("Equipment", text.TagName(BuiltInTags.Find(BuiltInTags.EquipmentPath)!));
        text.FollowGame("unknown");
        Assert.AreEqual("Save changes", text.Get("common.save"));
        text.FollowGame("Français");
        Assert.AreEqual("Valider", text.Get("common.save"));
        text.FollowGame("French (France)");
        Assert.AreEqual("fr_fr", text.Language);
        text.Select("en");
        text.FollowGame("fr");
        Assert.AreEqual("en_us", text.Language);
        text.Select("auto");
        Assert.AreEqual("fr_fr", text.Language);
        files.Put("tags/de_de.json", """{"tag.name.tool":"Werkzeug"}""");
        text.Reload("de-DE");
        Assert.AreEqual("Werkzeug", text.Get("tag.name.tool"));
        Assert.AreEqual("Source mod", text.Get("rule.name.ModName"));
        Assert.AreEqual("Save changes", text.Get("common.save"));
    }

    /// <summary>Malformed files, invalid values and format errors fall back by key and never leak into other domains.</summary>
    [TestMethod]
    public void BrokenOverridesFallBackToLooseThenEmbeddedEnglish()
    {
        using var files = new LanguageFiles();
        files.Put("en_us.json", """{"common.save":"Apply","common.cancel":"{7}"}""");
        files.Put("tags/en_us.json", "not JSON");
        files.Put("fr.json", """{"common.save":" ","common.cancel":null,"editor.title":"Tri","rule.title":"wrong domain"}""");
        files.Put("rules/fr.json", """{"rule.title":"a","rule.title":"b"}""");
        files.Put("tags/fr.json", """{"tag.usedByTag":"{bad}","tag.title":"Étiquettes","tag.name.tool":42}""");
        var warnings = new List<string>();
        var text = new SorterText(files.Root, "fr", null, warnings.Add);
        Assert.IsTrue(warnings.Count >= 5);
        Assert.AreEqual("Tri", text.Get("editor.title"));
        Assert.AreEqual("Apply", text.Get("common.save"));
        Assert.AreEqual("Cancel", text.Get("common.cancel"));
        Assert.AreEqual("Custom rules", text.Get("rule.title"));
        Assert.AreEqual("Étiquettes", text.Get("tag.title"));
        Assert.AreEqual("Tools", text.Get("tag.name.tool"));
        Assert.AreEqual("Remove the reference to ‘{a}’ from the script in ‘b’ first.", text.Get("tag.usedByTag", "{a}", "b"));
        text.Select("../fr");
        Assert.AreEqual("en_us", text.Language);
        Assert.AreEqual("Default sorting", text.Get("rule.name.VisualSimilarity"));
    }

    /// <summary>Old and current stock labels translate together; custom labels and script keys stay intact.</summary>
    [TestMethod]
    public void LocalizedDisplayNamesNeverChangeProfiles()
    {
        var text = new SorterText(Root, "auto", "Chinese (Simplified)");
        var old = SortRule.FromVisualTag(BuiltInTags.VisualPath, false, "视觉同类相邻");
        var custom = SortRule.FromVisualTag(BuiltInTags.VisualPath, true, "My custom sort");
        var profile = ProfileStore.LoadWithDefaults(Path.Combine(Root, "rules"));
        var visual = profile.CustomTags.Single(tag => tag.Reference == BuiltInTags.VisualPath);
        var legacyTag = CustomTag.Visual("视觉同类相邻", visual.VisualScript!, BuiltInTags.VisualPath);
        Assert.AreEqual("默认排序", text.RuleName(old));
        Assert.AreEqual("默认排序", text.TagName(visual));
        Assert.AreEqual("默认排序", text.TagName(legacyTag));
        text.FollowGame("English");
        Assert.AreEqual("Default sorting", text.RuleName(old));
        Assert.AreEqual("Default sorting", text.TagName(visual));
        Assert.AreEqual("Default sorting", text.TagName(legacyTag));
        CollectionAssert.AreEqual(new[] { "Source mod", "Default sorting" }, profile.Rules.Select(text.RuleName).ToArray());
        CollectionAssert.AreEqual(new[] { "Group by item ID", "Item ID similarity", "Item ID", "Source mod", "Default sorting" },
            ProfileStore.ReadRuleFiles(Path.Combine(Root, "rules")).Select(text.RuleName).ToArray());
        Assert.AreEqual("My custom sort", text.RuleName(custom));
        Assert.AreEqual("My tag", text.TagName(new CustomTag("My tag", [])));
        Assert.AreEqual("视觉同类相邻", old.DisplayName);
        Assert.AreEqual(BuiltInTags.VisualPath, old.VisualTagReference);
        Assert.AreEqual(BuiltInTags.VisualPath, visual.Reference);
        text.Select("zh-CN");
        Assert.AreEqual("请先从标签“引用者”的脚本中移除对“原名”的引用。", text.Get("tag.usedByTag", "原名", "引用者"));
    }

    /// <summary>Player catalogs are separate, literal, additive and never interpreted as candidates.</summary>
    [TestMethod]
    public void CustomCatalogsRoundTripWithoutRenamingRulesOrTags()
    {
        using var files = new LanguageFiles();
        var text = new SorterText(files.Root, "en_us", null, message => Assert.Fail(message));
        var rule = new SortRule(RuleKind.Id, false, null, "清单");
        var candidate = new SortRule(RuleKind.Name, false, null, "清单");
        var tag = new CustomTag("清单", []);
        var profile = new SortProfile([rule, new SortRule(RuleKind.ModName, false, null, "来源模组")], [tag, .. BuiltInTags.Definitions]);
        text.RegisterNames(profile, [candidate]);
        string directory = Path.Combine(files.Root, "rules");
        string rules = Path.Combine(directory, "custom-names.json");
        string tags = Path.Combine(directory, "scripts", "custom-names.json");
        var ruleNames = (JObject)JObject.Parse(File.ReadAllText(rules))["default"]!;
        Assert.AreEqual(2, ruleNames.Count);
        Assert.AreEqual("清单", (string?)ruleNames["rule.custom.Name.清单"]);
        Assert.AreEqual(1, JObject.Parse(File.ReadAllText(tags))["default"]!.Count());
        files.Put("rules/en_us.json", """{"rule.custom.Id.清单":"old"}""");
        const string translated = """{"en-US":{"rule.custom.Id.清单":"List {1}"},"default":{"rule.custom.Id.清单":"My list"}}""";
        File.WriteAllText(rules, translated);
        File.WriteAllText(tags, """{"en_us":{"tag.custom.清单":"Contents"},"zh_cn":{"tag.custom.清单":"内容"}}""");
        text.RegisterNames(profile, [candidate]);
        text.Reload("en_us");
        Assert.AreEqual("List {1}", text.RuleName(rule));
        Assert.AreEqual("清单", text.RuleName(candidate));
        Assert.AreEqual("Contents", text.TagName(tag));
        Assert.AreEqual("My list", (string?)JObject.Parse(File.ReadAllText(rules))["default"]!["rule.custom.Id.清单"]);
        files.Put("zh_cn.json", "{}");
        text.Reload("zh_cn");
        Assert.AreEqual("List {1}", text.RuleName(rule));
        Assert.AreEqual("内容", text.TagName(tag));
        Assert.AreEqual("清单", rule.DisplayName);
        Assert.AreEqual("清单", tag.Name);
        File.WriteAllText(Path.Combine(directory, "one.json"), """{"kind":"Id"}""");
        File.WriteAllText(rules, "{broken");
        var warnings = new List<string>();
        var fallback = new SorterText(files.Root, "en_us", null, warnings.Add);
        fallback.RegisterNames(profile, []);
        Assert.IsTrue(warnings.Count > 0);
        Assert.AreEqual("{broken", File.ReadAllText(rules));
        Assert.AreEqual("Contents", fallback.TagName(tag));
        Assert.AreEqual(1, ProfileStore.ReadRuleFiles(directory).Count);
    }

    /// <summary>Old shipped Chinese labels are aliases only; fresh saves use language keys.</summary>
    [TestMethod]
    public void LegacyPresetNamesBecomeStableKeysWhilePlayerNamesRemainLiteral()
    {
        using var files = new LanguageFiles();
        var text = new SorterText(Root, "en_us", null);
        string directory = Path.Combine(files.Root, "rules");
        var legacy = new SortRule(RuleKind.ModName, true, null, "来源模组");
        var personal = new SortRule(RuleKind.Name, false, null, "我的清单");
        ProfileStore.Save(directory, new SortProfile([legacy, personal]));
        var saved = ProfileStore.LoadWithDefaults(directory);
        Assert.IsTrue(File.Exists(Path.Combine(directory, "mod-name.json")));
        Assert.AreEqual("rule.name.ModName", saved.Rules[0].DisplayName);
        Assert.AreEqual("Source mod", text.RuleName(saved.Rules[0]));
        Assert.AreEqual("我的清单", text.RuleName(saved.Rules[1]));
        foreach (var stock in saved.CustomTags)
        {
            Assert.AreEqual(stock.Name, "tag.name." + Path.GetFileNameWithoutExtension(stock.Reference));
            Assert.IsTrue(stock.MatchesKey(BuiltInTags.LegacyName(stock)));
            Assert.AreEqual(text.Get(stock.Name), text.TagName(stock));
            Assert.AreNotEqual(stock.Name, text.TagName(stock));
        }
    }

    private sealed class LanguageFiles : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "irs-lang-" + Guid.NewGuid().ToString("N")));
        internal string Root => directory.FullName;
        internal void Put(string name, string content)
        {
            string path = Path.Combine(Root, "Lang", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }
        public void Dispose() => directory.Delete(true);
    }
}
