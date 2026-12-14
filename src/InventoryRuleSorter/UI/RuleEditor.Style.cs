using System;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private enum Menu { None, Style, Language }
    private readonly Action<string>? saveStyle, saveLanguage;
    private string initialStyle = MaterialScreen.DefaultId;
    private string initialLanguage = SorterText.Auto;
    private Menu menu;
    private int styleScroll;

    private void DrawStylePage()
    {
        theme.Surface(new Rect(14, 75, 800, 371), "input", theme.Well);
        DrawSelector(Menu.Style, 32, T("style.heading"), theme.SelectedPack, initialStyle);
        DrawSelector(Menu.Language, 420, T("language.heading"), Text.Choice, initialLanguage);

        EditorTheme.Fill(new Rect(32, 318, 758, 1), theme.Edge);
        GUI.Label(new Rect(32, 332, 182, 28), T("style.buttons"), theme.Heading);
        GUI.Label(new Rect(32, 373, 176, 38), T("style.icons"), theme.Body);
        Preview(226, ButtonPhase.Normal, T("style.normal"));
        Preview(374, ButtonPhase.Hover, T("style.hover"));
        Preview(522, ButtonPhase.Pressed, T("style.pressed"));
        Preview(670, ButtonPhase.Disabled, T("style.disabled"));

        void Preview(float x, ButtonPhase phase, string label)
        {
            GUI.Label(new Rect(x, 332, 120, 28), label, theme.Body);
            theme.PreviewIcons(new Rect(x, 373, 38, 38), phase);
        }
    }

    private void DrawSelector(Menu target, float x, string title, string current, string initial)
    {
        bool language = target == Menu.Language;
        int count = language ? Text.Choices.Count : theme.Styles.Count;
        int rows = Math.Min(count, 4);
        var trigger = new Rect(x, 128, 370, 32);
        var list = new Rect(x, trigger.yMax, trigger.width, rows * trigger.height);
        var evt = Event.current;
        if (menu == target && evt.type == EventType.MouseDown && !trigger.Contains(evt.mousePosition) && !list.Contains(evt.mousePosition))
            menu = Menu.None;

        GUI.Label(new Rect(x, 93, trigger.width, 32), title, theme.Heading);
        string label = language ? Text.LanguageName(current) : Text.StyleName(theme.CurrentStyle);
        if (theme.DropDown(trigger, label, menu == target))
        {
            GUI.FocusControl(null);
            menu = menu == target ? Menu.None : target;
            int index = 0;
            while (index < count && Id(index) != current) index++;
            styleScroll = Math.Min(index, count - rows);
        }
        if (menu != target)
        {
            if (language && current == SorterText.Auto)
                GUI.Label(new Rect(x, 167, trigger.width, 26), T("language.current", Text.LanguageName(Text.Language)), theme.Body);
            if (current != initial) GUI.Label(new Rect(x, 200, trigger.width, 28), T("style.preview"), theme.Hint);
            return;
        }
        if (evt.type == EventType.ScrollWheel && list.Contains(evt.mousePosition))
        {
            styleScroll = Math.Clamp(styleScroll + Math.Sign(evt.delta.y), 0, count - rows);
            evt.Use();
        }
        for (int row = 0; row < rows; row++)
        {
            int index = row + styleScroll;
            string id = Id(index);
            string name = language ? Text.LanguageName(id) : Text.StyleName(theme.Styles[index]);
            var rect = new Rect(x, list.y + row * trigger.height, list.width, trigger.height);
            if (!theme.Click(rect, name, selected: id == current, tooltip: name)) continue;
            menu = Menu.None;
            if (language) Text.Select(id);
            else theme.Select(id);
            break;
        }
        if (count > rows)
            GUI.Label(new Rect(x, list.yMax, list.width, 22), T("style.range", styleScroll + 1, styleScroll + rows, count), theme.Hint);

        string Id(int index) => language ? Text.Choices[index] : theme.Styles[index].Id;
    }
}
