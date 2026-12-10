#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    // Preserve the immutable groups (and their externally referenced names) when reordering.
    private readonly List<RuleGroup> draftTagGroups = new();
    private SortRule? tagRuleSource;
    private string tagRuleName = string.Empty, tagRuleFilter = string.Empty, ruleScript = string.Empty;
    private bool tagRuleDirty, confirmTagRuleDelete, scriptRuleMode;
    private RuleMatchField pickerField = RuleMatchField.Tag;
    private Vector2 tagRuleListScroll, tagGroupScroll, tagPickerScroll, ruleScriptScroll;
    private readonly List<string> tagPickerChoices = new();
    private string[]? tagPickerCatalog;
    private bool tagPickerNeedsRefresh = true;
    private const float TagRow = 29f;
    // Stable across UI languages for ruleGroup("Rule name", "Matched").
    private const string NewScriptGroupName = "Matched";
    private const string RuleScriptExample = "if (role(\"material\")) return false;\nreturn role(\"tool\") && (quality(\"cutting\") || quality(\"hammering\"));";

    private void ResetCustomRulesPage()
    {
        tagRuleListScroll = Vector2.zero;
        pickerField = RuleMatchField.Tag;
        tagRuleFilter = string.Empty;
        tagPickerNeedsRefresh = true;
        LoadCustomRuleDraft(null);
    }

    private void LoadCustomRuleDraft(SortRule? source)
    {
        tagRuleSource = source;
        tagRuleName = source?.DisplayName ?? string.Empty;
        scriptRuleMode = source != null && IsScriptPriorityRule(source);
        ruleScript = scriptRuleMode ? source!.Groups[0].Condition!.Script : string.Empty;
        draftTagGroups.Clear();
        if (!scriptRuleMode && source != null) draftTagGroups.AddRange(source.Groups);
        tagGroupScroll = tagPickerScroll = ruleScriptScroll = Vector2.zero;
        tagRuleDirty = confirmTagRuleDelete = false;
        error = null;
    }

    private static bool IsTagPriorityRule(SortRule rule) => rule.Kind == RuleKind.Group && rule.Groups.Count > 0 &&
        rule.Groups.All(group => group.Match.Count == 1 &&
            ((group.Match.TryGetValue(RuleMatchField.Tag, out var values) ||
              group.Match.TryGetValue(RuleMatchField.CustomTag, out values)) && values.Count == 1));

    private static bool IsScriptPriorityRule(SortRule rule) => rule.Kind == RuleKind.Group &&
        rule.Groups.Count == 1 && rule.Groups[0].Condition != null;

    private static bool IsEditableCustomRule(SortRule rule) => IsTagPriorityRule(rule) || IsScriptPriorityRule(rule);

    private static RuleMatchField TagField(RuleGroup group) =>
        group.Match.ContainsKey(RuleMatchField.Tag) ? RuleMatchField.Tag : RuleMatchField.CustomTag;

    private bool DraftContainsTag(RuleMatchField field, string name) =>
        draftTagGroups.Any(group => group.Match.TryGetValue(field, out var values) && KeyComparer.Equals(values[0], name));

    private void MarkTagRuleChanged()
    {
        tagRuleDirty = true;
        confirmTagRuleDelete = false;
        error = null;
    }

    private bool RejectCustomRule(string message)
    {
        error = message;
        return false;
    }

    // Only mutate the shared window draft after all local checks pass. Save binds the dependency graph.
    private bool CommitCustomRuleDraft()
    {
        if (!tagRuleDirty) return true;
        string name = tagRuleName.Trim();
        if (tagRuleSource == null && name.Length == 0 && draftTagGroups.Count == 0 && string.IsNullOrWhiteSpace(ruleScript))
        {
            LoadCustomRuleDraft(null);
            return true;
        }
        if (name.Length == 0) return RejectCustomRule(T("Enter a rule name.", "请输入规则名称。"));
        if (rules.Any(rule => rule != tagRuleSource && KeyComparer.Equals(DisplayName(rule), name)))
            return RejectCustomRule(T("Another active rule has that name. Choose a different name.", "已有启用的规则使用此名称，请换一个名称。"));
        int index = tagRuleSource == null ? 0 : rules.IndexOf(tagRuleSource);
        if (index < 0) return RejectCustomRule(T("This rule changed elsewhere. Discard this draft and reopen it.", "规则已在别处更改，请放弃草稿并重新打开。"));

        IReadOnlyList<RuleGroup> groups = draftTagGroups;
        if (scriptRuleMode)
        {
            if (string.IsNullOrWhiteSpace(ruleScript)) return RejectCustomRule(T("Enter a script that returns true or false.", "请输入返回 true 或 false 的脚本。"));
            RuleGroup? original = tagRuleSource?.Groups[0];
            try
            {
                groups = new[] { original?.Condition?.Script == ruleScript ? original :
                    new RuleGroup(original?.Name ?? NewScriptGroupName, new DynamicTagCondition(ruleScript)) };
            }
            catch (ArgumentException ex) { return RejectCustomRule(T("Script error: ", "脚本错误：") + ex.Message); }
        }
        else if (!ValidateTagRuleGroups()) return false;

        var updated = new SortRule(groups, tagRuleSource?.Descending ?? false, name);
        if (tagRuleSource == null) rules.Insert(0, updated);
        else rules[index] = updated;
        tagRuleSource = updated;
        tagRuleName = name;
        tagRuleDirty = confirmTagRuleDelete = false;
        SelectRule(index);
        error = null;
        return true;
    }

    private bool ValidateTagRuleGroups()
    {
        if (draftTagGroups.Count == 0) return RejectCustomRule(T("Add at least one tag.", "请至少添加一个标签。"));
        var native = new HashSet<string>(KeyComparer);
        var custom = new HashSet<string>(KeyComparer);
        foreach (RuleGroup group in draftTagGroups)
        {
            var field = TagField(group);
            string key = group.Match[field][0];
            if (!(field == RuleMatchField.Tag ? native : custom).Add(key))
                return RejectCustomRule(T("Remove the repeated tag: ", "请移除重复的标签：") + key);
            if (field == RuleMatchField.CustomTag && !customTags.Any(tag => KeyComparer.Equals(tag.Name, key)))
                return RejectCustomRule(T("Remove the missing custom tag: ", "请移除已不存在的自定义标签：") + key);
            // An imported native tag can be absent when its mod isn't installed. Preserve it.
        }
        return true;
    }

    private void DrawCustomRulesPage()
    {
        theme.Surface(new Rect(14, 75, 228, 371), "well", theme.Well);
        theme.Surface(new Rect(252, 75, 562, 371), "well", theme.Well);
        DrawTagRuleList();
        GUI.Label(new Rect(264, 83, 72, 28), T("Rule name", "规则名称"), theme.Body);
        GUI.SetNextControlName("irs-rule-name");
        string name = GUI.TextField(new Rect(340, 83, 236, 28), tagRuleName, theme.TextField);
        if (name != tagRuleName) { tagRuleName = name; MarkTagRuleChanged(); }
        bool chooseType = tagRuleSource == null && draftTagGroups.Count == 0 && string.IsNullOrWhiteSpace(ruleScript);
        string typeHint = T("Choose the type before adding tags or a script.", "请在添加标签或脚本前选择规则类型。");
        if (theme.Click(new Rect(584, 83, 107, 28), T("Tag order", "标签顺序"), selected: !scriptRuleMode, enabled: chooseType || !scriptRuleMode, tooltip: typeHint))
        { scriptRuleMode = false; GUI.FocusControl(null); }
        if (theme.Click(new Rect(696, 83, 105, 28), "JavaScript", selected: scriptRuleMode, enabled: chooseType || scriptRuleMode, tooltip: typeHint))
        { scriptRuleMode = true; GUI.FocusControl(null); }
        EditorTheme.Fill(new Rect(264, 122, 537, 1), theme.Edge);
        if (scriptRuleMode) DrawRuleScript();
        else
        {
            DrawTagPriority();
            EditorTheme.Fill(new Rect(552, 132, 1, 259), theme.Edge);
            DrawTagPicker();
        }
        if (theme.Click(new Rect(264, 405, 137, 28), T("Discard edits", "放弃本条修改"), enabled: tagRuleDirty,
            tooltip: T("Restore the last applied version of this rule.", "放弃本条草稿，恢复上次应用的内容。")))
        {
            LoadCustomRuleDraft(tagRuleSource != null && rules.Contains(tagRuleSource) ? tagRuleSource : null);
            GUI.FocusControl(null);
        }
        if (theme.Click(new Rect(409, 405, 137, 28), T("Apply rule", "应用本条规则"), primary: true, enabled: tagRuleDirty,
            tooltip: T("Update the active rules. Save changes to write them to disk.", "更新窗口内的启用规则；点击保存才会写入磁盘。")))
        {
            CommitCustomRuleDraft();
            GUI.FocusControl(null);
        }
        bool hasRule = tagRuleSource != null || !string.IsNullOrWhiteSpace(tagRuleName) ||
            draftTagGroups.Count > 0 || !string.IsNullOrWhiteSpace(ruleScript);
        if (theme.Click(new Rect(25, 369, 206, 28), T("Sorting stages…", "排序阶段…"), enabled: hasRule,
            tooltip: T("Apply this rule to the draft and arrange the rules that follow it.", "将本条规则应用到草稿，并调整排在它后面的规则。")))
        {
            if (!CommitCustomRuleDraft() || tagRuleSource == null) return;
            SelectRule(rules.IndexOf(tagRuleSource));
            ruleScroll.y = selection * RowHeight;
            ShowPage(Page.Priority);
        }
    }

    private void DrawRuleScript()
    {
        string group = tagRuleSource?.Groups[0].Name ?? NewScriptGroupName;
        DrawBuilderButtons(new Rect(548, 130, 253, 28), ruleScript, generated =>
        {
            if (ruleScript != generated) { ruleScript = generated; ruleScriptScroll = Vector2.zero; MarkTagRuleChanged(); }
        });
        GUI.Label(new Rect(264, 131, 278, 26), new GUIContent(T("Match group: ", "命中分组：") + group, group), theme.Heading);
        GUI.Label(new Rect(264, 160, 537, 31), T("Items returning true come first. The next rule breaks ties.", "返回 true 的物品优先排列。同组内由下一条规则比较。"), theme.Hint);
        var view = new Rect(264, 195, 537, 197);
        float width = view.width - 20;
        var style = theme.TextArea;
        string code = BlockGraphFile.Executable(ruleScript);
        var area = new Rect(0, 0, width, Mathf.Max(view.height, style.CalcHeight(new GUIContent(code), width) + style.lineHeight));
        ruleScriptScroll = GUI.BeginScrollView(view, ruleScriptScroll, area, false, true);
        GUI.SetNextControlName("irs-rule-script");
        string edited = GUI.TextArea(area, code, style);
        GUI.EndScrollView();
        if (edited != code) { ruleScript = edited; MarkTagRuleChanged(); }
        if (theme.Click(new Rect(620, 405, 181, 28), T("Insert tools example", "插入工具优先示例"), enabled: string.IsNullOrWhiteSpace(ruleScript)))
        {
            ruleScript = RuleScriptExample;
            ruleScriptScroll = Vector2.zero;
            MarkTagRuleChanged();
            GUI.FocusControl(null);
        }
    }

    private void DrawTagRuleList()
    {
        GUI.Label(new Rect(25, 83, 119, 28), T("Custom rules", "自定义规则"), theme.Heading);
        if (theme.Click(new Rect(145, 83, 86, 27), T("+ New rule", "+ 新建规则"),
            tooltip: T("New rules start at the top of the active rules.", "新规则会放在启用规则的首位。")) && CommitCustomRuleDraft())
        {
            LoadCustomRuleDraft(null);
            GUI.FocusControl(null);
        }
        var editable = rules.Where(IsEditableCustomRule).ToArray();
        var view = new Rect(23, 120, 210, 200);
        tagRuleListScroll = BeginTagRows(view, tagRuleListScroll, editable.Length);
        if (editable.Length == 0)
            GUI.Label(new Rect(3, 0, 183, 56), T("No tag or script rules yet.", "还没有启用的标签或脚本规则。"), theme.Hint);
        for (int i = 0; i < editable.Length; i++)
        {
            SortRule rule = editable[i];
            if (theme.Click(new Rect(2, TagRow * i, 186, 25), DisplayName(rule), selected: rule == tagRuleSource,
                tooltip: DisplayName(rule)) && rule != tagRuleSource && CommitCustomRuleDraft())
            {
                LoadCustomRuleDraft(rule);
                SelectRule(rules.IndexOf(rule));
                GUI.FocusControl(null);
                break;
            }
        }
        GUI.EndScrollView();
        GUI.Label(new Rect(25, 321, 205, 43), tagRuleSource == null
            ? T("New rules take first priority.", "新规则会放在启用规则的首位。")
            : scriptRuleMode ? T("Script rule · matches first", "脚本规则 · 命中优先")
            : tagRuleSource.Descending ? T("Matched groups sort in reverse.", "当前为降序，命中组逆序排列。")
            : T("Matched groups sort top to bottom.", "命中组按从上到下的顺序排列。"), theme.Hint);
        if (confirmTagRuleDelete)
        {
            if (theme.Click(new Rect(25, 405, 119, 28), T("Confirm delete", "确认删除")))
            {
                int index = tagRuleSource == null ? -1 : rules.IndexOf(tagRuleSource);
                if (index >= 0)
                {
                    rules.RemoveAt(index);
                    SelectRule(selection > index ? selection - 1 : Math.Min(selection, rules.Count - 1));
                }
                LoadCustomRuleDraft(null);
                GUI.FocusControl(null);
            }
            if (theme.Click(new Rect(149, 405, 82, 28), T("Keep rule", "保留规则"))) confirmTagRuleDelete = false;
        }
        else if (theme.Click(new Rect(25, 405, 206, 28), T("Delete selected rule", "删除选中规则"), enabled: tagRuleSource != null))
            confirmTagRuleDelete = true;
    }

    private static Vector2 BeginTagRows(Rect view, Vector2 scroll, int count)
    {
        float height = Math.Max(view.height, count * TagRow);
        return GUI.BeginScrollView(view, scroll, new Rect(0, 0, view.width - 20, height), false, height > view.height);
    }

    private void DrawTagPriority()
    {
        GUI.Label(new Rect(264, 131, 279, 26), T("Match order", "标签匹配顺序"), theme.Heading);
        GUI.Label(new Rect(264, 159, 282, 28), T("First matching tag wins.", "物品归入最先命中的标签。"), theme.Hint);
        var view = new Rect(262, 193, 284, 198);
        tagGroupScroll = BeginTagRows(view, tagGroupScroll, draftTagGroups.Count);
        if (draftTagGroups.Count == 0)
            GUI.Label(new Rect(3, 0, 245, 54), T("Choose a tag on the right to start the order.", "从右侧选择第一个标签。"), theme.Hint);
        for (int i = 0; i < draftTagGroups.Count; i++)
        {
            RuleGroup group = draftTagGroups[i];
            RuleMatchField field = TagField(group);
            string key = group.Match[field][0];
            bool builtIn = field == RuleMatchField.Tag;
            bool missing = builtIn ? !nativeTags.Contains(key, KeyComparer) : !customTags.Any(tag => KeyComparer.Equals(tag.Name, key));
            string source = builtIn ? T("Game", "既有") : T("Custom", "自定");
            string tip = source + ": " + key + T(" · Group: ", " · 分组：") + group.Name;
            if (missing) tip += T(" (not in this catalog)", "（当前目录中不存在）");
            float y = i * TagRow;
            GUI.Label(new Rect(2, y, 170, 25), new GUIContent($"{i + 1:00}  {source}  {(missing ? "? " : "")}{key}", tip), theme.Body);
            if (theme.Click(new Rect(177, y, 25, 25), "↑", enabled: i > 0, tooltip: T("Match earlier", "提前匹配")))
            { Swap(draftTagGroups, i, i - 1); MarkTagRuleChanged(); break; }
            if (theme.Click(new Rect(206, y, 25, 25), "↓", enabled: i + 1 < draftTagGroups.Count, tooltip: T("Match later", "延后匹配")))
            { Swap(draftTagGroups, i, i + 1); MarkTagRuleChanged(); break; }
            if (theme.Click(new Rect(235, y, 25, 25), "×", tooltip: T("Remove tag from order", "从顺序中移除此标签")))
            { draftTagGroups.RemoveAt(i); MarkTagRuleChanged(); break; }
        }
        GUI.EndScrollView();
    }

    private void DrawTagPicker()
    {
        bool native = pickerField == RuleMatchField.Tag;
        GUI.Label(new Rect(564, 131, 237, 26), T("Add tags", "添加标签"), theme.Heading);
        if (theme.Click(new Rect(564, 161, 118, 25), T("Game / mods", "原版 / 模组"), selected: native) && !native)
            SetTagPickerField(RuleMatchField.Tag);
        if (theme.Click(new Rect(687, 161, 114, 25), T("Custom", "自定义"), selected: !native) && native)
            SetTagPickerField(RuleMatchField.CustomTag);
        GUI.Label(new Rect(564, 193, 48, 25), T("Filter", "搜索"), theme.Body);
        GUI.SetNextControlName("irs-rule-tag-filter");
        string filter = GUI.TextField(new Rect(614, 193, 187, 25), tagRuleFilter, theme.TextField);
        if (filter != tagRuleFilter)
        {
            tagRuleFilter = filter;
            tagPickerScroll = Vector2.zero;
            tagPickerNeedsRefresh = true;
        }
        if (tagPickerNeedsRefresh || tagPickerCatalog != nativeTags)
        {
            tagPickerChoices.Clear();
            IEnumerable<string> choices = pickerField == RuleMatchField.Tag ? nativeTags : customTags.Select(tag => tag.Name);
            string query = tagRuleFilter.Trim();
            tagPickerChoices.AddRange(choices.Where(key => !string.IsNullOrWhiteSpace(key)).Select(key => key.Trim())
                .Where(key => key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).Distinct(KeyComparer).OrderBy(key => key, KeyComparer));
            tagPickerCatalog = nativeTags;
            tagPickerNeedsRefresh = false;
        }
        var view = new Rect(562, 226, 241, 207);
        tagPickerScroll = BeginTagRows(view, tagPickerScroll, tagPickerChoices.Count);
        if (tagPickerChoices.Count == 0)
            GUI.Label(new Rect(3, 0, 211, 55), tagRuleFilter.Trim().Length != 0 ? T("No matching tags.", "没有符合搜索的标签。")
                : pickerField == RuleMatchField.Tag ? T("No tags in this item catalog.", "当前物品目录中没有既有标签。")
                : T("Create a tag on the Custom tags page.", "请先到自定义标签页创建标签。"), theme.Hint);
        int first = Math.Max(0, (int)(tagPickerScroll.y / TagRow));
        int end = Math.Min(tagPickerChoices.Count, first + (int)Math.Ceiling(view.height / TagRow) + 1);
        for (int i = first; i < end; i++)
        {
            string key = tagPickerChoices[i];
            bool alreadyAdded = DraftContainsTag(pickerField, key);
            if (!theme.Click(new Rect(2, i * TagRow, 216, 25), (alreadyAdded ? "✓  " : "+  ") + key,
                enabled: !alreadyAdded, tooltip: key)) continue;
            string groupName = key;
            for (int suffix = 1; draftTagGroups.Any(g => KeyComparer.Equals(g.Name, groupName)); suffix++)
                groupName = pickerField + ":" + key + (suffix == 1 ? string.Empty : "#" + suffix);
            draftTagGroups.Add(new RuleGroup(groupName, new Dictionary<RuleMatchField, IReadOnlyList<string>> { [pickerField] = new[] { key } }));
            tagGroupScroll.y = Math.Max(0, draftTagGroups.Count * TagRow - 198);
            MarkTagRuleChanged();
            break;
        }
        GUI.EndScrollView();
    }

    private void SetTagPickerField(RuleMatchField field)
    {
        pickerField = field;
        tagRuleFilter = string.Empty;
        tagPickerScroll = Vector2.zero;
        tagPickerNeedsRefresh = true;
    }
}
