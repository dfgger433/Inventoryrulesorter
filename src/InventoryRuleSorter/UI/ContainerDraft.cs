using UnityEngine;

namespace InventoryRuleSorter;

internal sealed class ContainerDraft
{
    internal bool Reverse { get; set; }
    internal KeyCode Key { get; private set; }
    internal bool Listening { get; set; }

    internal ContainerDraft(bool reverse, KeyCode key)
    {
        Reverse = reverse;
        Key = key == KeyCode.Escape ? KeyCode.None : key;
    }

    internal bool Capture(KeyCode key)
    {
        if (!Listening || key == KeyCode.None) return false;
        Key = key == KeyCode.Escape ? KeyCode.None : key;
        Listening = false;
        return true;
    }
}
