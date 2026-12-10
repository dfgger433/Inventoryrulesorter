#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private Action<ScriptPredicate>? pickerAccept;
    private bool ScriptPickerOpen => pickerAccept != null;
    private string pickerFunction = "tag", pickerFirst = "", pickerSecond = "";
    private string[] firstValues = Array.Empty<string>(), secondValues = Array.Empty<string>();
    private Vector2 firstScroll, secondScroll;
    private string firstFilter = "", secondFilter = "";

    private void PickScriptPredicate(ScriptPredicate? current, Action<ScriptPredicate> accept)
    {
        pickerAccept = accept;
        pickerFunction = current?.Function ?? "tag";
        pickerFirst = current?.First ?? "";
        pickerSecond = current?.Second ?? "";
        RefreshPickerChoices();
        GUI.FocusControl(null);
    }

    private void CancelScriptPicker() => pickerAccept = null;

    private string FunctionLabel(string fn) => fn switch
    {
        "tag" => T("Game / mod tag", "原版 / 模组标签"), "group" => T("Custom tag", "自定义标签"),
        "quality" => T("Quality", "制作性质"), "hasQuality" => T("Has any quality", "具有任意制作性质"),
        "rule" => T("Named rule", "命名规则"), "ruleGroup" => T("Rule group", "规则中的分组"),
        "role" => T("Recipe role", "配方用途"), _ => T("Item field", "物品字段"),
    };

    private string DescribeScriptPredicate(ScriptPredicate predicate) => FunctionLabel(predicate.Function) +
        (predicate.First.Length > 0 ? " · " + predicate.First : "") +
        (predicate.Second.Length > 0 ? " · " + predicate.Second : "");

    private IEnumerable<SortRule> NamedGroupRules() => rules.Where(rule => rule.Kind == RuleKind.Group && rule.DisplayName != null)
        .GroupBy(rule => rule.DisplayName!, KeyComparer).Where(group => group.Count() == 1).Select(group => group.First());

    private static string[] SortedValues(IEnumerable<string> values) => values.Where(v => !string.IsNullOrWhiteSpace(v))
        .Distinct(KeyComparer).OrderBy(v => v, KeyComparer).ToArray();

    private void RefreshPickerChoices()
    {
        IEnumerable<string> first = pickerFunction switch
        {
            "tag" => nativeTags, "group" => customTags.Select(tag => tag.Name),
            "quality" => scriptCatalog.SelectMany(item => item.CraftingQualities.Keys),
            "rule" or "ruleGroup" => NamedGroupRules().Select(rule => rule.DisplayName!),
            "role" => new[] { "tool", "material" }, "matches" => ScriptPredicate.Fields.Select(field => field.ToString()),
            _ => Array.Empty<string>(),
        };
        firstValues = SortedValues(first);
        firstFilter = "";
        firstScroll = Vector2.zero;
        RefreshSecondChoices();
    }

    private void RefreshSecondChoices()
    {
        IEnumerable<string> values = Array.Empty<string>();
        if (pickerFunction == "ruleGroup") values = NamedGroupRules().Where(r => KeyComparer.Equals(r.DisplayName, pickerFirst))
            .SelectMany(r => r.Groups.Select(g => g.Name).GroupBy(n => n, KeyComparer).Where(g => g.Count() == 1).Select(g => g.Key));
        else if (pickerFunction == "matches" && ScriptPredicate.TryGetField(pickerFirst, out var field))
            values = field switch
            {
                RuleMatchField.Tag => nativeTags, RuleMatchField.Quality => scriptCatalog.SelectMany(i => i.CraftingQualities.Keys),
                RuleMatchField.Id => scriptCatalog.Select(i => i.Id), RuleMatchField.Name => scriptCatalog.Select(i => i.Name),
                RuleMatchField.Category => scriptCatalog.Select(i => i.Category), RuleMatchField.EquipmentSlot => scriptCatalog.Select(i => i.EquipmentSlot),
                RuleMatchField.ModId => scriptCatalog.Select(i => i.ModId), RuleMatchField.ModName => scriptCatalog.Select(i => i.ModName),
                RuleMatchField.Liquid => scriptCatalog.SelectMany(i => i.LiquidContents.Keys), RuleMatchField.AmmoType => scriptCatalog.Select(i => i.AmmoType),
                RuleMatchField.BatteryType => scriptCatalog.Select(i => i.BatteryType),
                RuleMatchField.HasAmmo or RuleMatchField.HasBattery or RuleMatchField.HasLiquid => new[] { "true", "false" },
                _ => Array.Empty<string>(),
            };
        secondValues = SortedValues(values);
        secondFilter = "";
        secondScroll = Vector2.zero;
    }

    private void DrawScriptPicker()
    {
        theme.Surface(new Rect(14, 75, 217, 371), "well", theme.Well);
        theme.Surface(new Rect(241, 75, 573, 371), "well", theme.Well);
        GUI.Label(new Rect(26, 84, 190, 27), T("Choose a test", "选择判断条件"), theme.Heading);
        int index = 0;
        foreach (string fn in ScriptPredicate.Functions)
        {
            if (theme.Click(new Rect(26, 122 + index++ * 36, 190, 29), FunctionLabel(fn), selected: pickerFunction == fn) && fn != pickerFunction)
            {
                pickerFunction = fn; pickerFirst = pickerSecond = "";
                RefreshPickerChoices();
                GUI.FocusControl(null);
            }
        }
        int count = ScriptPredicate.Arity(pickerFunction);
        if (count == 0) GUI.Label(new Rect(255, 85, 540, 40), T("Tests whether this item provides a crafting quality.", "判断物品是否具有任意制作性质。"), theme.Body);
        else
        {
            string firstLabel = pickerFunction == "matches" ? T("Field", "字段") : pickerFunction == "ruleGroup" ? T("Rule", "规则") : FunctionLabel(pickerFunction);
            string first = DrawPickerValues(254, count == 2 ? 261 : 545, firstLabel, pickerFirst, firstValues, ref firstScroll, ref firstFilter, "irs-pick-first-filter");
            if (first != pickerFirst) { pickerFirst = first; pickerSecond = ""; RefreshSecondChoices(); }
            if (count == 2) pickerSecond = DrawPickerValues(532, 269, pickerFunction == "ruleGroup" ? T("Group", "分组") : T("Value", "值"), pickerSecond, secondValues, ref secondScroll, ref secondFilter, "irs-pick-second-filter");
        }
        bool valid = ScriptPredicate.Validate(pickerFunction, pickerFirst.Trim(), pickerSecond.Trim()) == ScriptPredicate.Problem.None;
        if (pickerFunction is "group" or "rule" or "ruleGroup") valid &= firstValues.Contains(pickerFirst.Trim(), KeyComparer);
        if (pickerFunction == "ruleGroup") valid &= secondValues.Contains(pickerSecond.Trim(), KeyComparer);
        if (!valid) GUI.Label(new Rect(26, 462, 460, 34), T("Select or enter a valid value for this test.", "请选择或填写该条件的有效值。"), theme.FooterHint);
        if (theme.Click(new Rect(501, 466, 126, 28), T("Cancel", "取消"))) { CancelScriptPicker(); GUI.FocusControl(null); return; }
        if (theme.Click(new Rect(634, 466, 178, 28), T("Use condition", "使用条件"), primary: true, enabled: valid))
        {
            var apply = pickerAccept;
            var result = new ScriptPredicate(pickerFunction, pickerFirst, pickerSecond);
            CancelScriptPicker(); GUI.FocusControl(null); apply?.Invoke(result);
        }
    }

    private string DrawPickerValues(float x, float width, string title, string value, string[] choices, ref Vector2 scroll, ref string filter, string filterControl)
    {
        GUI.Label(new Rect(x, 84, width, 26), title, theme.Heading);
        string updated = GUI.TextField(new Rect(x, 119, width, 27), value, theme.TextField);
        GUI.Label(new Rect(x, 155, 55, 25), T("Filter", "筛选"), theme.Body);
        GUI.SetNextControlName(filterControl);
        string query = GUI.TextField(new Rect(x + 58, 155, width - 58, 25), filter, theme.TextField);
        if (query != filter) { filter = query; scroll = Vector2.zero; }
        if (query.Length > 0) choices = choices.Where(choice => choice.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        var view = new Rect(x, 188, width, 245);
        const float pitch = 28;
        scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, width - 20, Mathf.Max(view.height, pitch * choices.Length)));
        int first = Math.Max(0, (int)(scroll.y / pitch));
        int end = Math.Min(choices.Length, first + (int)(view.height / pitch) + 2);
        for (int i = first; i < end; i++)
            if (theme.Click(new Rect(0, i * pitch, width - 21, pitch - 3), choices[i], selected: KeyComparer.Equals(updated, choices[i]), tooltip: choices[i]))
            { updated = choices[i]; GUI.FocusControl(null); }
        GUI.EndScrollView();
        return updated;
    }
}
