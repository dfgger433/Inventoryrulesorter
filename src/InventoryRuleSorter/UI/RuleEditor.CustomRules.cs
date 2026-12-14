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
    private string? tagPickerLanguage;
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
        if (source?.VisualTagReference is string visualTag) draftTagGroups.Add(TagRuleDraft.Group(visualTag, draftTagGroups));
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
        if (name.Length == 0) return RejectCustomRule(T("rule.enterName"));
        if (rules.Any(rule => rule != tagRuleSource && (KeyComparer.Equals(rule.DisplayName, name) || KeyComparer.Equals(DisplayName(rule), name))))
            return RejectCustomRule(T("rule.nameTaken"));
        int index = tagRuleSource == null ? 0 : rules.IndexOf(tagRuleSource);
        if (index < 0) return RejectCustomRule(T("rule.changed"));

        if (!ValidateTagRuleGroups()) return false;
        var updated = TagRuleDraft.Build(draftTagGroups, customTags, tagRuleSource?.Descending ?? false, name);
        updated.SourcePath = tagRuleSource?.SourcePath;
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
        if (draftTagGroups.Count == 0) return RejectCustomRule(T("rule.needTag"));
        var custom = new HashSet<string>(KeyComparer);
        foreach (RuleGroup group in draftTagGroups)
        {
            string key = TagRuleDraft.Key(group);
            var tag = customTags.Find(tag => tag.MatchesKey(key));
            if (tag == null)
                return RejectCustomRule(T("rule.removeMissing", key));
            if (!custom.Add(tag.Reference))
                return RejectCustomRule(T("rule.removeDuplicate", Text.TagName(tag)));
            if (tag.Distance != null && draftTagGroups.Count != 1)
                return RejectCustomRule(T("rule.visualOnly"));
        }
        return true;
    }

    private void DrawCustomRulesPage()
    {
        theme.Surface(new Rect(14, 75, 228, 371), "input", theme.Well);
        theme.Surface(new Rect(252, 75, 562, 371), "input", theme.Well);
        DrawTagRuleList();
        GUI.Label(new Rect(264, 83, 72, 28), T("rule.nameLabel"), theme.Body);
        GUI.SetNextControlName("irs-rule-name");
        // Keep the stored name until the user actually edits the translated field.
        string label = tagRuleSource != null && tagRuleName == tagRuleSource.DisplayName ? DisplayName(tagRuleSource) : tagRuleName;
        string name = GUI.TextField(new Rect(340, 83, 236, 28), label, theme.TextField);
        if (name != label) { tagRuleName = name; MarkTagRuleChanged(); }
        EditorTheme.Fill(new Rect(264, 122, 537, 1), theme.Edge);
        DrawTagPriority();
        EditorTheme.Fill(new Rect(552, 132, 1, 259), theme.Edge);
        DrawTagPicker();
        if (theme.Click(new Rect(264, 405, 137, 28), T("rule.discard"), enabled: tagRuleDirty,
            tooltip: T("rule.discardHint")))
        {
            LoadCustomRuleDraft(tagRuleSource != null && rules.Contains(tagRuleSource) ? tagRuleSource : null);
            GUI.FocusControl(null);
        }
        if (theme.Click(new Rect(409, 405, 137, 28), T("rule.apply"), primary: true, enabled: tagRuleDirty,
            tooltip: T("rule.applyHint")))
        {
            CommitCustomRuleDraft();
            GUI.FocusControl(null);
        }
        bool hasRule = tagRuleSource != null || !string.IsNullOrWhiteSpace(tagRuleName) || draftTagGroups.Count > 0;
        if (theme.Click(new Rect(25, 369, 206, 28), T("rule.stages"), enabled: hasRule,
            tooltip: T("rule.stagesHint")))
        {
            if (!CommitCustomRuleDraft() || tagRuleSource == null) return;
            SelectRule(rules.IndexOf(tagRuleSource));
            ruleScroll.y = selection * RowHeight;
            ShowPage(Page.Priority);
        }
    }

    private void DrawTagRuleList()
    {
        GUI.Label(new Rect(25, 83, 119, 28), T("rule.title"), theme.Heading);
        if (theme.Click(new Rect(145, 83, 86, 27), T("rule.new"),
            tooltip: T("rule.newHint")) && CommitCustomRuleDraft())
        {
            LoadCustomRuleDraft(null);
            GUI.FocusControl(null);
        }
        var editable = rules.Where(TagRuleDraft.CanEdit).ToArray();
        var view = new Rect(23, 120, 210, 200);
        tagRuleListScroll = BeginTagRows(view, tagRuleListScroll, editable.Length);
        if (editable.Length == 0)
            GUI.Label(new Rect(3, 0, 183, 56), T("rule.empty"), theme.Hint);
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
        theme.EndList();
        GUI.Label(new Rect(25, 321, 205, 43), tagRuleSource == null
            ? T("rule.first")
            : tagRuleSource.VisualTagName != null ? T("rule.visual")
            : tagRuleSource.Descending ? T("rule.reverse")
            : T("rule.forward"), theme.Hint);
        if (confirmTagRuleDelete)
        {
            if (theme.Click(new Rect(25, 405, 119, 28), T("rule.confirmDelete")))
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
            if (theme.Click(new Rect(149, 405, 82, 28), T("rule.keep"))) confirmTagRuleDelete = false;
        }
        else if (theme.Click(new Rect(25, 405, 206, 28), T("rule.delete"), enabled: tagRuleSource != null))
            confirmTagRuleDelete = true;
    }

    private Vector2 BeginTagRows(Rect view, Vector2 scroll, int count) =>
        theme.BeginList(view, scroll, count * TagRow);

    private void DrawTagPriority()
    {
        GUI.Label(new Rect(264, 131, 279, 26), T("rule.matchOrder"), theme.Heading);
        GUI.Label(new Rect(264, 159, 282, 28), HasVisualTag ? T("rule.visualHint")
            : T("rule.matchHint"), theme.Hint);
        var view = new Rect(262, 193, 284, 198);
        tagGroupScroll = BeginTagRows(view, tagGroupScroll, draftTagGroups.Count);
        if (draftTagGroups.Count == 0)
            GUI.Label(new Rect(3, 0, 245, 54), T("rule.chooseTag"), theme.Hint);
        for (int i = 0; i < draftTagGroups.Count; i++)
        {
            RuleGroup group = draftTagGroups[i];
            string key = TagRuleDraft.Key(group);
            var tag = customTags.Find(tag => tag.MatchesKey(key));
            string tip = tag == null ? T("rule.missing", key) : Text.TagHint(tag);
            float y = i * TagRow;
            GUI.Label(new Rect(2, y, 170, 25), new GUIContent($"{i + 1:00}  {(tag == null ? tip : Text.TagName(tag))}", tip), theme.Body);
            if (theme.Click(new Rect(177, y, 25, 25), "↑", enabled: i > 0, tooltip: T("rule.earlier")))
            { Swap(draftTagGroups, i, i - 1); MarkTagRuleChanged(); break; }
            if (theme.Click(new Rect(206, y, 25, 25), "↓", enabled: i + 1 < draftTagGroups.Count, tooltip: T("rule.later")))
            { Swap(draftTagGroups, i, i + 1); MarkTagRuleChanged(); break; }
            if (theme.Click(new Rect(235, y, 25, 25), "×", tooltip: T("rule.removeTag")))
            { draftTagGroups.RemoveAt(i); MarkTagRuleChanged(); break; }
        }
        theme.EndList();
    }

    private bool HasVisualTag => draftTagGroups.Count != 0 && customTags.Any(tag =>
        tag.Distance != null && tag.MatchesKey(TagRuleDraft.Key(draftTagGroups[0])));

    private void DrawTagPicker()
    {
        GUI.Label(new Rect(564, 131, 237, 26), T("rule.addTags"), theme.Heading);
        GUI.Label(new Rect(564, 160, 48, 25), T("rule.filter"), theme.Body);
        GUI.SetNextControlName("irs-rule-tag-filter");
        string filter = GUI.TextField(new Rect(614, 160, 187, 25), tagRuleFilter, theme.TextField);
        if (filter != tagRuleFilter)
        {
            tagRuleFilter = filter;
            tagPickerScroll = Vector2.zero;
            tagPickerNeedsRefresh = true;
        }
        if (tagPickerNeedsRefresh || tagPickerLanguage != Text.Language)
        {
            tagPickerChoices.Clear();
            string query = tagRuleFilter.Trim();
            tagPickerChoices.AddRange(customTags.Where(tag => tag.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                Text.TagName(tag).Contains(query, StringComparison.OrdinalIgnoreCase)).OrderBy(Text.TagName, KeyComparer));
            tagPickerLanguage = Text.Language;
            tagPickerNeedsRefresh = false;
        }
        var view = new Rect(562, 193, 241, 240);
        tagPickerScroll = BeginTagRows(view, tagPickerScroll, tagPickerChoices.Count);
        if (tagPickerChoices.Count == 0)
            GUI.Label(new Rect(3, 0, 211, 55), tagRuleFilter.Trim().Length != 0 ? T("rule.noMatch")
                : T("rule.createTag"), theme.Hint);
        int first = Math.Max(0, (int)(tagPickerScroll.y / TagRow));
        int end = Math.Min(tagPickerChoices.Count, first + (int)Math.Ceiling(view.height / TagRow) + 1);
        bool visual = HasVisualTag;
        for (int i = first; i < end; i++)
        {
            var tag = tagPickerChoices[i];
            string key = Text.TagName(tag);
            bool alreadyAdded = draftTagGroups.Any(group => tag.MatchesKey(TagRuleDraft.Key(group)));
            bool incompatible = visual || (tag.Distance != null && draftTagGroups.Count > 0);
            if (!theme.Click(new Rect(2, i * TagRow, 216, 25), (alreadyAdded ? "✓  " : "+  ") + key,
                enabled: !alreadyAdded && !incompatible, tooltip: incompatible && !alreadyAdded
                    ? T("rule.visualOnly") : Text.TagHint(tag))) continue;
            draftTagGroups.Add(TagRuleDraft.Group(tag.Reference, draftTagGroups, tag.Name));
            tagGroupScroll.y = Math.Max(0, draftTagGroups.Count * TagRow - 198);
            MarkTagRuleChanged();
            break;
        }
        theme.EndList();
    }
}
