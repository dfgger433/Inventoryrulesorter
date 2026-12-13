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
            return !context.group('工具') && !context.group('装备') && item.isRecipeMaterial;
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
    private float tagTextHeight;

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
        theme.Surface(new Rect(14, 75, 244, 371), "well", theme.Well);
        theme.Surface(new Rect(270, 75, 544, 371), "well", theme.Well);
        GUI.Label(new Rect(25, 82, 137, 26), T("Custom tags", "自定义标签"), theme.Heading);
        if (theme.Click(new Rect(166, 82, 81, 27), T("+ New", "+ 新建")) && CommitCustomTagDraft())
        {
            GUI.FocusControl(null);
            SelectTag(-1, create: true);
        }

        var list = new Rect(24, 118, 224, 270);
        tagListScroll = GUI.BeginScrollView(list, tagListScroll, new Rect(0, 0, 201, customTags.Count * RowHeight));
        for (int i = 0; i < customTags.Count; i++)
        {
            string name = customTags[i].Name;
            if (theme.Click(new Rect(1, i * RowHeight + 1, 198, 28), name, selected: tagIndex == i, tooltip: name) &&
                i != tagIndex && CommitCustomTagDraft())
            {
                GUI.FocusControl(null);
                SelectTag(i);
                break;
            }
        }
        GUI.EndScrollView();
        if (customTags.Count == 0)
            GUI.Label(new Rect(26, 120, 215, 42), T("No custom tags yet.", "尚无自定义标签。"), theme.Hint);
        GUI.Label(new Rect(25, 391, 221, 45), T("Game tags are separate, even when names match.", "同名的原版标签和自定义标签互不影响。"), theme.Hint);

        if (tagIndex < 0 && !creatingTag)
        {
            GUI.Label(new Rect(283, 85, 517, 28), T("Select or create a tag", "选择或新建标签"), theme.Heading);
            return;
        }

        bool visual = !creatingTag && customTags[tagIndex].Distance != null;
        CustomTag? builtIn = creatingTag ? null : BuiltInTags.Find(customTags[tagIndex].Name);
        GUI.Label(new Rect(283, 83, 310, 27), creatingTag ? T("New tag", "新建标签") : T("Edit tag", "编辑标签"), theme.Heading);
        string removeLabel = builtIn == null
            ? (confirmTagRemoval ? T("Confirm removal", "确认移除") : T("Remove tag", "移除标签"))
            : (confirmTagRemoval ? T("Confirm reset", "确认恢复") : T("Reset to default", "恢复默认"));
        if (!creatingTag && theme.Click(new Rect(660, 82, 141, 26), removeLabel,
            enabled: builtIn == null || !ReferenceEquals(builtIn, customTags[tagIndex])) && RequestTagRemoval(builtIn))
        {
            GUI.FocusControl(null);
            return;
        }
        GUI.Label(new Rect(283, 117, 65, 27), T("Name", "名称"), theme.Body);
        if (builtIn == null)
        {
            GUI.SetNextControlName("irs-tag-name");
            UpdateTagText(ref tagName, GUI.TextField(new Rect(349, 117, 452, 27), tagName, theme.TextField));
        }
        else GUI.Label(new Rect(349, 117, 452, 27), tagName, theme.Body);
        if (visual)
        {
            GUI.Label(new Rect(283, 150, 518, 34), T("Visual JavaScript · classifyItem(item, context) and score(distance)",
                "视觉排序 JavaScript · classifyItem 分类，score 评分"), theme.Hint);
            DrawTagTextArea(new Rect(283, 187, 518, 209), ref tagScript, ref tagScriptScroll, "irs-tag-js");
        }
        else DrawMembershipTag();

        if (theme.Click(new Rect(530, 406, 128, 28), T("Discard edits", "撤销编辑"), enabled: TagHasEdits || creatingTag || confirmTagRemoval))
        {
            GUI.FocusControl(null);
            int index = creatingTag && customTags.Count > 0 ? 0 : tagIndex;
            SelectTag(index);
        }
        if (theme.Click(new Rect(664, 406, 137, 28), T("Apply tag", "应用到草稿"), enabled: TagHasEdits,
            tooltip: T("Keep this tag in the draft until Save changes.", "暂存此标签，点击“保存更改”后写入配置。")) && CommitCustomTagDraft())
            GUI.FocusControl(null);
    }

    private void DrawMembershipTag()
    {
        if (theme.Click(new Rect(283, 154, 251, 28), T("Item IDs", "静态物品 ID"), selected: !editingTagScript))
        { editingTagScript = false; GUI.FocusControl(null); }
        if (theme.Click(new Rect(540, 154, 261, 28), "JavaScript", selected: editingTagScript))
        { editingTagScript = true; GUI.FocusControl(null); }
        if (editingTagScript)
        {
            GUI.Label(new Rect(283, 184, 518, 34), T("matches(item, context) checks unlisted items. Leave blank for IDs only.", "未列出的物品由 matches(item, context) 判断；留空则只匹配静态 ID。"), theme.Hint);
            DrawTagTextArea(new Rect(283, 219, 518, 140), ref tagScript, ref tagScriptScroll, "irs-tag-js");
            GUI.Label(new Rect(283, 367, 150, 28), T("Script examples", "脚本示例"), theme.Body);
            bool tools = theme.Click(new Rect(440, 367, 176, 28), T("Recipe tools", "配方工具"), tooltip: T("Replace the script with the recipe tools example.", "用配方工具示例替换当前脚本。"));
            bool materials = theme.Click(new Rect(622, 367, 179, 28), T("Recipe materials", "配方材料"), tooltip: T("Replace the script with the recipe materials example.", "用配方材料示例替换当前脚本。"));
            if (tools || materials)
            {
                GUI.FocusControl(null);
                UpdateTagText(ref tagScript, tools ? ToolsTagScript : MaterialsTagScript);
                tagScriptScroll = Vector2.zero;
            }
        }
        else
        {
            GUI.Label(new Rect(283, 184, 518, 34), T("One ID per line. Listed IDs always match, even if the script excludes them.", "每行一个物品 ID，可填写未加载的 ID。静态 ID 始终匹配，优先于脚本。"), theme.Hint);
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
        float width = view.width - 20;
        GUIStyle style = theme.TextArea;
        if (measuredTagStyle != style || tagTextContent.text != value)
        {
            tagTextContent.text = value;
            measuredTagStyle = style;
            tagTextHeight = style.CalcHeight(tagTextContent, width) + style.lineHeight;
        }
        var area = new Rect(0, 0, width, Mathf.Max(view.height, tagTextHeight));
        scroll = GUI.BeginScrollView(view, scroll, area, false, true);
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
            error = T("Enter a tag name, or discard this edit.", "请输入标签名称，或撤销此次编辑。");
            return false;
        }
        if (customTags.Where((_, i) => i != tagIndex).Any(tag => KeyComparer.Equals(tag.Name, name)))
        {
            error = T($"A custom tag named ‘{name}’ already exists.", $"自定义标签“{name}”已存在。");
            return false;
        }
        CustomTag? original = creatingTag ? null : customTags[tagIndex];
        if (original != null && !KeyComparer.Equals(original.Name, name) && ScriptReferencesTag(original.Name)) return false;

        CustomTag replacement;
        try
        {
            if (original?.Distance != null) replacement = CustomTag.Visual(name, tagScript);
            else
            {
                var condition = tagScript == initialTagScript ? original?.Condition : string.IsNullOrWhiteSpace(tagScript) ? null : DynamicTagCondition.FromJavaScript(tagScript);
                replacement = new CustomTag(name, tagIdsText.Split(TagLineBreaks, StringSplitOptions.RemoveEmptyEntries), condition);
            }
        }
        catch (Exception ex) when (ex is ArgumentException || ex is FormatException)
        {
            editingTagScript = true;
            error = T("JavaScript: ", "脚本错误：") + ex.Message;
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
            error = T($"Remove the reference to ‘{name}’ from the script in ‘{owner.Name}’ first.", $"请先从标签“{owner.Name}”的脚本中移除对“{name}”的引用。");
            return true;
        }
        foreach (SortRule rule in rules)
        {
            if (rule.Kind != RuleKind.Group) continue;
            RuleGroup? group = rule.Groups.FirstOrDefault(g => UsesTag(g.Condition));
            if (group == null) continue;
            error = T($"Remove the reference to ‘{name}’ from the script in ‘{DisplayName(rule)} / {group.Name}’ first.",
                $"请先从规则“{DisplayName(rule)}”的分组“{group.Name}”脚本中移除对“{name}”的引用。");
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

        string name = customTags[tagIndex].Name;
        SortRule? rule = rules.Find(r => KeyComparer.Equals(r.VisualTagName, name) || r.Groups.Any(g => ReferencesTag(g, name)));
        if (rule != null)
        {
            error = T($"Remove the reference to ‘{name}’ from rule ‘{DisplayName(rule)}’ first.", $"请先从规则“{DisplayName(rule)}”移除对“{name}”的引用。");
            return false;
        }
        if (ScriptReferencesTag(name)) return false;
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
            rules[i] = new SortRule(groups, rule.Descending, rule.DisplayName);
        }
    }
}
