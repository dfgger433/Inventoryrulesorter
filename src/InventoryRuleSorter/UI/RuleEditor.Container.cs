using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private ContainerDraft? containerDraft;

    private void DrawContainerPage(ContainerDraft draft)
    {
        theme.Surface(new Rect(14, 75, 800, 371), "input", theme.Well);
        GUI.Label(new Rect(26, 94, 480, 28), T("container.reverse"), theme.Heading);
        GUI.Label(new Rect(26, 132, 540, 60), T("container.reverseHint"), theme.Hint);
        if (theme.Toggle(new Rect(606, 96, 180, 32), draft.Reverse,
            draft.Reverse ? T("common.on") : T("common.off"))) draft.Reverse = !draft.Reverse;
        EditorTheme.Fill(new Rect(26, 206, 776, 1), theme.Edge);
        GUI.Label(new Rect(26, 222, 480, 28), T("container.key"), theme.Heading);
        GUI.Label(new Rect(26, 260, 540, 64), T("container.keyHint"), theme.Hint);
        string label = draft.Listening ? T("container.listening") : Text.KeyName(draft.Key);
        if (theme.Click(new Rect(606, 224, 180, 32), label, selected: draft.Listening))
        {
            GUI.FocusControl(null);
            draft.Listening = !draft.Listening;
        }
    }
}
