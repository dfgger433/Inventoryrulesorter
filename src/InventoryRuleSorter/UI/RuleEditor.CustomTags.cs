#nullable enable

using System;
using System.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private const string ToolsTagScript = """
        function matches(item, context) {
            const names = Object.keys(item.qualities).map(name => name.toLowerCase());
            const cutsOrHammers = names.includes('cutting') || names.includes('hammering');
            return cutsOrHammers
                && item.roles.includes('tool')
                && !item.roles.includes('material');
        }
        """;
    private const string MaterialsTagScript = """
        function matches(item, context) {
            return !context.group('./rules/scripts/tool.js') && !context.group('./rules/scripts/equipment.js') && item.isRecipeMaterial;
        }
        """;
    private static readonly char[] TagLineBreaks = { '\r', '\n' };
    private int tagIndex = -1;
    private bool creatingTag, editingTagScript, confirmTagRemoval;
    private string tagName = string.Empty, tagIdsText = string.Empty, initialTagIds = string.Empty, tagScript = string.Empty;
    private string initialTagScript = string.Empty;
    private Vector2 tagListScroll, tagIdsScroll, tagScriptScroll;
    private readonly GUIContent tagTextContent = new();
    private GUIStyle? measuredTagStyle;
    private float tagTextHeight, measuredTagWidth;

    private void ResetCustomTagsPage()
    {
        tagListScroll = Vector2.zero;
        SelectTag(customTags.Count > 0 ? 0 : -1);
    }

    private void SelectTag(int index, bool create = false)
    {
        tagIndex = index;
        creatingTag = create;
        editingTagScript = confirmTagRemoval = false;
        CustomTag? tag = index < 0 ? null : customTags[index];
        tagName = tag?.Name ?? string.Empty;
        tagIdsText = initialTagIds = tag == null ? string.Empty : string.Join("\n", tag.ItemIds);
        tagScript = initialTagScript = tag?.VisualScript ?? tag?.Condition?.EditorSource ?? string.Empty;
        tagIdsScroll = tagScriptScroll = Vector2.zero;
        error = null;
    }

    private bool TagHasEdits => tagIdsText != initialTagIds || tagName != (tagIndex < 0 ? string.Empty : customTags[tagIndex].Name) ||
        tagScript != initialTagScript;

    private void DrawCustomTagsPage()
    {
        theme.Surface(new Rect(14, 75, 244, 371), "input", theme.Well);
        theme.Surface(new Rect(270, 75, 544, 371), "input", theme.Well);
        GUI.Label(new Rect(25, 82, 137, 26), T("tag.title"), theme.Heading);
        if (theme.Click(new Rect(166, 82, 81, 27), T("tag.new")) && CommitCustomTagDraft())
        {
            GUI.FocusControl(null);
            SelectTag(-1, create: true);
        }

        var list = new Rect(24, 118, 224, 270);
        tagListScroll = theme.BeginList(list, tagListScroll, customTags.Count * RowHeight);
        for (int i = 0; i < customTags.Count; i++)
        {
            string name = Text.TagName(customTags[i]);
            if (theme.Click(new Rect(1, i * RowHeight + 1, 198, 28), name, selected: tagIndex == i, tooltip: Text.TagHint(customTags[i])) &&
                i != tagIndex && CommitCustomTagDraft())
            {
                GUI.FocusControl(null);
                SelectTag(i);
                break;
            }
        }
        theme.EndList();
        if (customTags.Count == 0)
            GUI.Label(new Rect(26, 120, 215, 42), T("tag.empty"), theme.Hint);
        GUI.Label(new Rect(25, 391, 221, 45), T("tag.separate"), theme.Hint);

        if (tagIndex < 0 && !creatingTag)
        {
            GUI.Label(new Rect(283, 85, 517, 28), T("tag.select"), theme.Heading);
            return;
        }

        bool visual = !creatingTag && customTags[tagIndex].Distance != null;
        CustomTag? builtIn = creatingTag ? null : BuiltInTags.Find(customTags[tagIndex].Reference);
        GUI.Label(new Rect(283, 83, 310, 27), creatingTag ? T("tag.create") : T("tag.edit"), theme.Heading);
        string removeLabel = builtIn == null
            ? (confirmTagRemoval ? T("tag.confirmRemove") : T("tag.remove"))
            : (confirmTagRemoval ? T("tag.confirmReset") : T("tag.reset"));
        if (!creatingTag && theme.Click(new Rect(660, 82, 141, 26), removeLabel,
            enabled: builtIn == null || (!customTags[tagIndex].ExternalDefault && !ReferenceEquals(builtIn, customTags[tagIndex]))) && RequestTagRemoval(builtIn))
        {
            GUI.FocusControl(null);
            return;
        }
        GUI.Label(new Rect(283, 117, 65, 27), T("tag.nameLabel"), theme.Body);
        if (builtIn == null)
        {
            GUI.SetNextControlName("irs-tag-name");
            string label = !creatingTag && tagName == customTags[tagIndex].Name ? Text.TagName(customTags[tagIndex]) : tagName;
            string edited = GUI.TextField(new Rect(349, 117, 452, 27), label, theme.TextField);
            if (edited != label) UpdateTagText(ref tagName, edited);
        }
        else GUI.Label(new Rect(349, 117, 452, 27), Text.TagName(customTags[tagIndex]), theme.Body);
        if (visual)
        {
            GUI.Label(new Rect(283, 150, 518, 34), T("tag.visualHint"), theme.Hint);
            DrawTagTextArea(new Rect(283, 187, 518, 209), ref tagScript, ref tagScriptScroll, "irs-tag-js");
        }
        else DrawMembershipTag();

        if (theme.Click(new Rect(530, 406, 128, 28), T("tag.discard"), enabled: TagHasEdits || creatingTag || confirmTagRemoval))
        {
            GUI.FocusControl(null);
            int index = creatingTag && customTags.Count > 0 ? 0 : tagIndex;
            SelectTag(index);
        }
        if (theme.Click(new Rect(664, 406, 137, 28), T("tag.apply"), enabled: TagHasEdits,
            tooltip: T("tag.applyHint")) && CommitCustomTagDraft())
            GUI.FocusControl(null);
    }

    private void DrawMembershipTag()
    {
        if (theme.Click(new Rect(283, 154, 251, 28), T("tag.ids"), selected: !editingTagScript))
        { editingTagScript = false; GUI.FocusControl(null); }
        if (theme.Click(new Rect(540, 154, 261, 28), T("tag.script"), selected: editingTagScript))
        { editingTagScript = true; GUI.FocusControl(null); }
        if (editingTagScript)
        {
            GUI.Label(new Rect(283, 184, 518, 34), T("tag.scriptHint"), theme.Hint);
            DrawTagTextArea(new Rect(283, 219, 518, 140), ref tagScript, ref tagScriptScroll, "irs-tag-js");
            GUI.Label(new Rect(283, 367, 150, 28), T("tag.examples"), theme.Body);
            bool tools = theme.Click(new Rect(440, 367, 176, 28), T("tag.tools"), tooltip: T("tag.toolsHint"));
            bool materials = theme.Click(new Rect(622, 367, 179, 28), T("tag.materials"), tooltip: T("tag.materialsHint"));
            if (tools || materials)
            {
                GUI.FocusControl(null);
                UpdateTagText(ref tagScript, tools ? ToolsTagScript : MaterialsTagScript);
                tagScriptScroll = Vector2.zero;
            }
        }
        else
        {
            GUI.Label(new Rect(283, 184, 518, 34), T("tag.idsHint"), theme.Hint);
            DrawTagTextArea(new Rect(283, 219, 518, 177), ref tagIdsText, ref tagIdsScroll, "irs-tag-ids");
        }
    }

    private void UpdateTagText(ref string value, string edited)
    {
        if (value == edited) return;
        value = edited;
        confirmTagRemoval = false;
        error = null;
    }

    private void DrawTagTextArea(Rect view, ref string value, ref Vector2 scroll, string control)
    {
        theme.Surface(view, GUI.GetNameOfFocusedControl() == control ? "inputFocused" : "input", theme.Well);
        view = new Rect(view.x + 3, view.y + 3, view.width - 6, view.height - 6);
        // Keep the text wrapping width stable as the scrollbar appears or disappears.
        float width = view.width - (EditorTheme.ScrollbarWidth + 6);
        GUIStyle style = theme.TextArea;
        if (measuredTagStyle != style || measuredTagWidth != width || tagTextContent.text != value)
        {
            tagTextContent.text = value;
            measuredTagStyle = style;
            measuredTagWidth = width;
            tagTextHeight = style.CalcHeight(tagTextContent, width) + style.lineHeight;
        }
        var area = new Rect(0, 0, width, Mathf.Max(view.height, tagTextHeight));
        scroll = theme.BeginScroll(view, scroll, area.height);
        GUI.SetNextControlName(control);
        string text = GUI.TextArea(area, value, style);
        GUI.EndScrollView();
        UpdateTagText(ref value, text);
    }

    private bool CommitCustomTagDraft()
    {
        if (!TagHasEdits) return true;
        string name = tagName.Trim();
        if (name.Length == 0)
        {
            error = T("tag.enterName");
            return false;
        }
        if (customTags.Where((_, i) => i != tagIndex).Any(tag => tag.MatchesKey(name)))
        {
            error = T("tag.nameTaken", name);
            return false;
        }
        CustomTag? original = creatingTag ? null : customTags[tagIndex];
        if (original != null && !KeyComparer.Equals(original.Name, name) && ScriptReferencesTag(original.Name)) return false;

        CustomTag replacement;
        try
        {
            string? reference = original?.Reference == original?.Name ? null : original?.Reference;
            if (original?.Distance != null) replacement = CustomTag.Visual(name, tagScript, reference);
            else
            {
                var condition = tagScript == initialTagScript ? original?.Condition : string.IsNullOrWhiteSpace(tagScript) ? null : DynamicTagCondition.FromJavaScript(tagScript);
                replacement = new CustomTag(name, tagIdsText.Split(TagLineBreaks, StringSplitOptions.RemoveEmptyEntries), condition, reference);
            }
        }
        catch (Exception ex) when (ex is ArgumentException || ex is FormatException)
        {
            editingTagScript = true;
            error = T("tag.scriptError", Text.Diagnostic(ex, "tag.invalidScript"));
            warn?.Invoke($"Invalid script for tag '{name}': {ex}");
            return false;
        }
        bool keepScriptTab = editingTagScript;
        if (creatingTag)
        {
            tagIndex = customTags.Count;
            customTags.Add(replacement);
            tagListScroll.y = tagIndex * RowHeight;
        }
        else
        {
            if (original!.Name != name) RenameTagInRules(original.Name, name);
            customTags[tagIndex] = replacement;
        }
        SelectTag(tagIndex);
        editingTagScript = keepScriptTab;
        return true;
    }

    private bool ScriptReferencesTag(string name)
    {
        string reference = "custom:" + name;
        bool UsesTag(DynamicTagCondition? script) => script?.References.Contains(reference, KeyComparer) == true;
        CustomTag? owner = customTags.Where((_, i) => i != tagIndex).FirstOrDefault(tag => UsesTag(tag.Condition) ||
            tag.Distance?.References.Contains(reference, KeyComparer) == true);
        if (owner != null)
        {
            error = T("tag.usedByTag", Text.TagName(customTags[tagIndex]), Text.TagName(owner));
            return true;
        }
        foreach (SortRule rule in rules)
        {
            if (rule.Kind != RuleKind.Group) continue;
            RuleGroup? group = rule.Groups.FirstOrDefault(g => UsesTag(g.Condition));
            if (group == null) continue;
            error = T("tag.usedByGroup", Text.TagName(customTags[tagIndex]), DisplayName(rule), Text.GroupName(group, customTags));
            return true;
        }
        return false;
    }

    private bool RequestTagRemoval(CustomTag? builtIn)
    {
        if (builtIn != null)
        {
            if (!confirmTagRemoval) { confirmTagRemoval = true; error = null; return false; }
            customTags[tagIndex] = builtIn;
            SelectTag(tagIndex);
            return true;
        }

        var selected = customTags[tagIndex];
        string name = selected.Name;
        SortRule? rule = rules.Find(r => (r.VisualTagReference is string key && selected.MatchesKey(key)) ||
            r.Groups.Any(g => ReferencesTag(g, name) || ReferencesTag(g, selected.Reference)));
        if (rule != null)
        {
            error = T("tag.usedByRule", Text.TagName(selected), DisplayName(rule));
            return false;
        }
        if (ScriptReferencesTag(name) || (selected.Reference != name && ScriptReferencesTag(selected.Reference))) return false;
        if (!confirmTagRemoval) { confirmTagRemoval = true; error = null; return false; }
        customTags.RemoveAt(tagIndex);
        SelectTag(Math.Min(tagIndex, customTags.Count - 1));
        return true;
    }

    private static bool ReferencesTag(RuleGroup group, string name) =>
        group.Match.TryGetValue(RuleMatchField.CustomTag, out var values) && values.Contains(name, KeyComparer);

    private void RenameTagInRules(string oldName, string newName)
    {
        for (int i = 0; i < rules.Count; i++)
        {
            SortRule rule = rules[i];
            if (KeyComparer.Equals(rule.VisualTagName, oldName))
            {
                rules[i] = SortRule.FromVisualTag(newName, rule.Descending, rule.DisplayName);
                continue;
            }
            if (rule.Kind != RuleKind.Group || !rule.Groups.Any(g => ReferencesTag(g, oldName))) continue;
            var groups = rule.Groups.Select(group =>
            {
                if (!ReferencesTag(group, oldName)) return group;
                var match = group.Match.ToDictionary(pair => pair.Key, pair => pair.Value);
                match[RuleMatchField.CustomTag] = match[RuleMatchField.CustomTag]
                    .Select(value => KeyComparer.Equals(value, oldName) ? newName : value).ToArray();
                return new RuleGroup(group.Name, match);
            });
            rules[i] = new SortRule(groups, rule.Descending, rule.DisplayName) { SourcePath = rule.SourcePath };
        }
    }
}
