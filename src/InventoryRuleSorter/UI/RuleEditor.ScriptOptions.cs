#nullable enable

using System.Collections.Generic;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private ScriptOptions optionForm = new();
    private Vector2 optionScroll;
    private bool OptionBuilderImported { get; set; }

    private void OpenOptionBuilder(string source)
    {
        OptionBuilderImported = ScriptOptions.TryImport(source, out optionForm);
        optionScroll = Vector2.zero;
    }

    private string BuildOptionScript() => optionForm.BuildScript();

    private void DrawOptionBuilder()
    {
        theme.Surface(new Rect(14, 75, 800, 371), "well", theme.Well);
        GUI.Label(new Rect(26, 81, 155, 28), T("Match conditions", "匹配条件"), theme.Heading);
        GUI.Label(new Rect(187, 81, 611, 28), T("Add a condition, then choose its field and value. Empty groups are skipped.",
            "添加条件后选择字段和值。留空的组不参与判断。"), theme.Hint);
        EditorTheme.Fill(new Rect(26, 114, 776, 1), theme.Edge);

        var view = new Rect(24, 122, 780, 270);
        float height = GroupHeight(optionForm.All) + GroupHeight(optionForm.Any) + GroupHeight(optionForm.None);
        optionScroll = GUI.BeginScrollView(view, optionScroll, new Rect(0, 0, 756, Mathf.Max(view.height, height)), false, height > view.height);
        float y = 0;
        DrawOptionGroup(ref y, optionForm.All, T("ALL · Require every condition", "ALL · 必须全部满足"));
        DrawOptionGroup(ref y, optionForm.Any, T("ANY · Require at least one", "ANY · 至少满足一个"));
        DrawOptionGroup(ref y, optionForm.None, T("NONE · Exclude any match", "NONE · 命中任一项即排除"));
        GUI.EndScrollView();

        EditorTheme.Fill(new Rect(26, 398, 776, 1), theme.Edge);
        GUI.Label(new Rect(26, 401, 776, 39), optionForm.Count == 0
            ? T("No conditions: returns true for every item.", "尚无条件：所有物品都会匹配（返回 true）。")
            : T("Returns true only when all configured groups pass; otherwise returns false.",
                "所有已设置的组都通过时返回 true，否则返回 false。"), theme.Body);
    }

    private static float GroupHeight(List<ScriptPredicate> group) => 40 + 30 * Mathf.Max(1, group.Count);

    private void DrawOptionGroup(ref float y, List<ScriptPredicate> group, string title)
    {
        GUI.Label(new Rect(2, y, 520, 27), title, theme.Heading);
        bool room = optionForm.Count < ScriptOptions.MaxConditions;
        if (theme.Click(new Rect(622, y, 130, 26), T("+ Add condition", "+ 添加条件"), enabled: room,
            tooltip: room ? title : T("Condition limit reached: ", "已达到条件上限：") + ScriptOptions.MaxConditions))
            PickScriptPredicate(null, selected => SetOptionPredicate(group, -1, selected));
        y += 31;
        if (group.Count == 0)
        {
            GUI.Label(new Rect(15, y, 617, 25), T("No restriction", "不限制"), theme.Hint);
            y += 30;
        }
        for (int i = 0; i < group.Count; i++)
        {
            var current = group[i];
            GUI.Label(new Rect(15, y, 559, 26), new GUIContent(DescribeScriptPredicate(current), current.ToScript()), theme.Body);
            if (theme.Click(new Rect(582, y, 80, 26), T("Edit", "修改")))
            {
                int index = i;
                PickScriptPredicate(current, selected => SetOptionPredicate(group, index, selected));
            }
            bool remove = theme.Click(new Rect(669, y, 83, 26), T("Remove", "删除"));
            y += 30;
            if (remove) { group.RemoveAt(i); builderError = null; break; }
        }
        y += 9;
    }

    private void SetOptionPredicate(List<ScriptPredicate> group, int index, ScriptPredicate selected)
    {
        var previous = index < 0 ? null : group[index];
        if (index < 0) group.Add(selected);
        else group[index] = selected;
        if (BuildOptionScript().Length > ScriptOptions.MaxScriptLength)
        {
            if (index < 0) group.RemoveAt(group.Count - 1);
            else group[index] = previous!;
            builderError = T("That value would exceed the script length limit. Choose a shorter value or remove a condition.",
                "该值会使脚本超长，请选择较短的值或删除一个条件。");
            return;
        }
        builderError = null;
    }
}
