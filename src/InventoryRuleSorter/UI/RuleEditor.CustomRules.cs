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
    private string tagRuleName = string.Empty, tagRuleFilter = string.Empty;
    private bool tagRuleDirty, confirmTagRuleDelete;
    private Vector2 tagRuleListScroll, tagGroupScroll, tagPickerScroll;
    private readonly List<CustomTag> tagPickerChoices = new();
    private bool tagPickerNeedsRefresh = true;
    private const float TagRow = 29f;

    private void ResetCustomRulesPage()
    {
        tagRuleListScroll = Vector2.zero;
        tagRuleFilter = string.Empty;
        tagPickerNeedsRefresh = true;
        LoadCustomRuleDraft(null);
    }

    private void LoadCustomRuleDraft(SortRule? source)
    {
        tagRuleSource = source;
        tagRuleName = source?.DisplayName ?? string.Empty;
        draftTagGroups.Clear();
        if (source?.VisualTagName is string visualTag) draftTagGroups.Add(TagRuleDraft.Group(visualTag, draftTagGroups));
        else if (source != null) draftTagGroups.AddRange(source.Groups);
        tagGroupScroll = tagPickerScroll = Vector2.zero;
        tagRuleDirty = confirmTagRuleDelete = false;
        error = null;
    }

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
        if (tagRuleSource == null && name.Length == 0 && draftTagGroups.Count == 0)
        {
            LoadCustomRuleDraft(null);
            return true;
        }
        if (name.Length == 0) return RejectCustomRule(T("Enter a rule name.", "请输入规则名称。"));
        if (rules.Any(rule => rule != tagRuleSource && KeyComparer.Equals(DisplayName(rule), name)))
            return RejectCustomRule(T("Another active rule has that name. Choose a different name.", "已有启用的规则使用此名称，请换一个名称。"));
        int index = tagRuleSource == null ? 0 : rules.IndexOf(tagRuleSource);
        if (index < 0) return RejectCustomRule(T("This rule changed elsewhere. Discard this draft and reopen it.", "规则已在别处更改，请放弃草稿并重新打开。"));

        if (!ValidateTagRuleGroups()) return false;
        var updated = TagRuleDraft.Build(draftTagGroups, customTags, tagRuleSource?.Descending ?? false, name);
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
        var custom = new HashSet<string>(KeyComparer);
        foreach (RuleGroup group in draftTagGroups)
        {
            string key = TagRuleDraft.Key(group);
            if (!custom.Add(key))
                return RejectCustomRule(T("Remove the repeated tag: ", "请移除重复的标签：") + key);
            var tag = customTags.Find(tag => KeyComparer.Equals(tag.Name, key));
            if (tag == null)
                return RejectCustomRule(T("Remove the missing custom tag: ", "请移除已不存在的自定义标签：") + key);
            if (tag.Distance != null && draftTagGroups.Count != 1)
                return RejectCustomRule(T("Use a visual tag on its own.", "视觉标签需单独使用。"));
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
        EditorTheme.Fill(new Rect(264, 122, 537, 1), theme.Edge);
        DrawTagPriority();
        EditorTheme.Fill(new Rect(552, 132, 1, 259), theme.Edge);
        DrawTagPicker();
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
        bool hasRule = tagRuleSource != null || !string.IsNullOrWhiteSpace(tagRuleName) || draftTagGroups.Count > 0;
        if (theme.Click(new Rect(25, 369, 206, 28), T("Sorting stages…", "排序阶段…"), enabled: hasRule,
            tooltip: T("Apply this rule to the draft and arrange the rules that follow it.", "将本条规则应用到草稿，并调整排在它后面的规则。")))
        {
            if (!CommitCustomRuleDraft() || tagRuleSource == null) return;
            SelectRule(rules.IndexOf(tagRuleSource));
            ruleScroll.y = selection * RowHeight;
            ShowPage(Page.Priority);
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
        var editable = rules.Where(TagRuleDraft.CanEdit).ToArray();
        var view = new Rect(23, 120, 210, 200);
        tagRuleListScroll = BeginTagRows(view, tagRuleListScroll, editable.Length);
        if (editable.Length == 0)
            GUI.Label(new Rect(3, 0, 183, 56), T("No custom tag rules yet.", "还没有启用的自定义标签规则。"), theme.Hint);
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
            : tagRuleSource.VisualTagName != null ? T("Visual sorting", "视觉排序")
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
        GUI.Label(new Rect(264, 159, 282, 28), HasVisualTag ? T("Visual tags sort on their own.", "视觉标签单独排序。")
            : T("First matching tag wins.", "物品归入最先命中的标签。"), theme.Hint);
        var view = new Rect(262, 193, 284, 198);
        tagGroupScroll = BeginTagRows(view, tagGroupScroll, draftTagGroups.Count);
        if (draftTagGroups.Count == 0)
            GUI.Label(new Rect(3, 0, 245, 54), T("Choose a tag on the right to start the order.", "从右侧选择第一个标签。"), theme.Hint);
        for (int i = 0; i < draftTagGroups.Count; i++)
        {
            RuleGroup group = draftTagGroups[i];
            string key = TagRuleDraft.Key(group);
            bool missing = !customTags.Any(tag => KeyComparer.Equals(tag.Name, key));
            string tip = missing ? T("Missing tag: ", "标签不存在：") + key : key;
            float y = i * TagRow;
            GUI.Label(new Rect(2, y, 170, 25), new GUIContent($"{i + 1:00}  {(missing ? "? " : "")}{key}", tip), theme.Body);
            if (theme.Click(new Rect(177, y, 25, 25), "↑", enabled: i > 0, tooltip: T("Match earlier", "提前匹配")))
            { Swap(draftTagGroups, i, i - 1); MarkTagRuleChanged(); break; }
            if (theme.Click(new Rect(206, y, 25, 25), "↓", enabled: i + 1 < draftTagGroups.Count, tooltip: T("Match later", "延后匹配")))
            { Swap(draftTagGroups, i, i + 1); MarkTagRuleChanged(); break; }
            if (theme.Click(new Rect(235, y, 25, 25), "×", tooltip: T("Remove tag from order", "从顺序中移除此标签")))
            { draftTagGroups.RemoveAt(i); MarkTagRuleChanged(); break; }
        }
        GUI.EndScrollView();
    }

    private bool HasVisualTag => draftTagGroups.Count != 0 && customTags.Any(tag =>
        tag.Distance != null && KeyComparer.Equals(tag.Name, TagRuleDraft.Key(draftTagGroups[0])));

    private void DrawTagPicker()
    {
        GUI.Label(new Rect(564, 131, 237, 26), T("Add custom tags", "添加自定义标签"), theme.Heading);
        GUI.Label(new Rect(564, 160, 48, 25), T("Filter", "搜索"), theme.Body);
        GUI.SetNextControlName("irs-rule-tag-filter");
        string filter = GUI.TextField(new Rect(614, 160, 187, 25), tagRuleFilter, theme.TextField);
        if (filter != tagRuleFilter)
        {
            tagRuleFilter = filter;
            tagPickerScroll = Vector2.zero;
            tagPickerNeedsRefresh = true;
        }
        if (tagPickerNeedsRefresh)
        {
            tagPickerChoices.Clear();
            string query = tagRuleFilter.Trim();
            tagPickerChoices.AddRange(customTags.Where(tag => tag.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(tag => tag.Name, KeyComparer));
            tagPickerNeedsRefresh = false;
        }
        var view = new Rect(562, 193, 241, 240);
        tagPickerScroll = BeginTagRows(view, tagPickerScroll, tagPickerChoices.Count);
        if (tagPickerChoices.Count == 0)
            GUI.Label(new Rect(3, 0, 211, 55), tagRuleFilter.Trim().Length != 0 ? T("No matching tags.", "没有符合搜索的标签。")
                : T("Create a tag on the Custom tags page.", "请先到自定义标签页创建标签。"), theme.Hint);
        int first = Math.Max(0, (int)(tagPickerScroll.y / TagRow));
        int end = Math.Min(tagPickerChoices.Count, first + (int)Math.Ceiling(view.height / TagRow) + 1);
        bool visual = HasVisualTag;
        for (int i = first; i < end; i++)
        {
            var tag = tagPickerChoices[i];
            string key = tag.Name;
            bool alreadyAdded = draftTagGroups.Any(group => KeyComparer.Equals(TagRuleDraft.Key(group), key));
            bool incompatible = visual || (tag.Distance != null && draftTagGroups.Count > 0);
            if (!theme.Click(new Rect(2, i * TagRow, 216, 25), (alreadyAdded ? "✓  " : "+  ") + key,
                enabled: !alreadyAdded && !incompatible, tooltip: incompatible && !alreadyAdded
                    ? T("Use a visual tag on its own.", "视觉标签需单独使用。") : key)) continue;
            draftTagGroups.Add(TagRuleDraft.Group(key, draftTagGroups));
            tagGroupScroll.y = Math.Max(0, draftTagGroups.Count * TagRow - 198);
            MarkTagRuleChanged();
            break;
        }
        GUI.EndScrollView();
    }

}
