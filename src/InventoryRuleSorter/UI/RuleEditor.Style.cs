using System;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private readonly Action<string>? saveStyle;
    private string initialStyle = MaterialScreen.DefaultId;
    private bool styleMenuOpen;
    private int styleScroll;

    private void DrawStylePage()
    {
        theme.Surface(new Rect(14, 75, 800, 371), "well", theme.Well);
        GUI.Label(new Rect(32, 96, 338, 32), T("Interface style", "界面样式"), theme.Heading);
        GUI.Label(new Rect(32, 135, 338, 26), theme.SelectedPack, theme.Body);
        if (theme.SelectedPack != initialStyle)
            GUI.Label(new Rect(32, 168, 335, 28), T("Unsaved preview", "预览中，尚未保存"), theme.Hint);

        var trigger = new Rect(414, 98, 376, 32);
        var styles = theme.Styles;
        int rows = Math.Min(styles.Count, 5);
        var menu = new Rect(trigger.x, trigger.yMax, trigger.width, rows * trigger.height);
        var evt = Event.current;
        if (styleMenuOpen && evt.type == EventType.MouseDown && !trigger.Contains(evt.mousePosition) && !menu.Contains(evt.mousePosition))
            styleMenuOpen = false;

        var selected = theme.CurrentStyle;
        if (theme.DropDown(trigger, selected.Name(chinese), styleMenuOpen))
        {
            GUI.FocusControl(null);
            styleMenuOpen = !styleMenuOpen;
            styleScroll = Math.Min(styles.IndexOf(selected), styles.Count - rows);
        }
        if (styleMenuOpen)
        {
            if (evt.type == EventType.ScrollWheel && menu.Contains(evt.mousePosition))
            {
                styleScroll = Math.Clamp(styleScroll + Math.Sign(evt.delta.y), 0, styles.Count - rows);
                evt.Use();
            }
            for (int row = 0; row < rows; row++)
            {
                var style = styles[row + styleScroll];
                var rect = new Rect(menu.x, menu.y + row * trigger.height, menu.width, trigger.height);
                if (!theme.Click(rect, style.Name(chinese), selected: style == selected, tooltip: style.Id)) continue;
                styleMenuOpen = false;
                theme.Select(style.Id);
                break;
            }
            if (styles.Count > rows)
                GUI.Label(new Rect(menu.x, menu.yMax, menu.width, 22), $"{styleScroll + 1}–{styleScroll + rows} / {styles.Count}", theme.Hint);
        }

        EditorTheme.Fill(new Rect(32, 318, 758, 1), theme.Edge);
        GUI.Label(new Rect(32, 332, 182, 28), T("Button preview", "按钮预览"), theme.Heading);
        GUI.Label(new Rect(32, 373, 176, 38), T("Backpack / Container", "背包设置 / 容器整理"), theme.Body);
        Preview(226, ButtonPhase.Normal, T("Normal", "常规"));
        Preview(374, ButtonPhase.Hover, T("Hover", "悬停"));
        Preview(522, ButtonPhase.Pressed, T("Pressed", "按下"));
        Preview(670, ButtonPhase.Disabled, T("Disabled", "禁用"));

        void Preview(float x, ButtonPhase phase, string label)
        {
            GUI.Label(new Rect(x, 332, 120, 28), label, theme.Body);
            theme.PreviewIcons(new Rect(x, 373, 38, 38), phase);
        }
    }
}
