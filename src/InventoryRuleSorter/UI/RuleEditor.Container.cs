using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private ContainerDraft? containerDraft;

    private void DrawContainerPage(ContainerDraft draft)
    {
        theme.Surface(new Rect(14, 75, 800, 371), "well", theme.Well);
        GUI.Label(new Rect(26, 94, 480, 28), T("Reverse sort order", "修改排序顺序"), theme.Heading);
        GUI.Label(new Rect(26, 132, 540, 60), T("Reverse the final rule order for containers only.",
            "开启后，容器按规则排序结果的相反顺序显示。其他列表不受影响。"), theme.Hint);
        if (theme.Toggle(new Rect(606, 96, 180, 32), draft.Reverse,
            draft.Reverse ? T("On", "已开启") : T("Off", "已关闭"))) draft.Reverse = !draft.Reverse;
        EditorTheme.Fill(new Rect(26, 206, 776, 1), theme.Edge);
        GUI.Label(new Rect(26, 222, 480, 28), T("Sort key", "排序按键设置"), theme.Heading);
        GUI.Label(new Rect(26, 260, 540, 64), T("Click to bind a key for the open container. Press Esc while listening to clear it.",
            "点击右侧按钮后按键，或按 Esc 移除绑定。快捷键只在容器打开时生效。"), theme.Hint);
        string label = draft.Listening ? T("Press a key…", "请按键…") :
            draft.Key == KeyCode.None ? T("None", "无") : draft.Key.ToString();
        if (theme.Click(new Rect(606, 224, 180, 32), label, selected: draft.Listening))
        {
            GUI.FocusControl(null);
            draft.Listening = !draft.Listening;
        }
    }
}
