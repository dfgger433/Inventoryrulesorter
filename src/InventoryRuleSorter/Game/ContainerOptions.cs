using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using UnityEngine;

[assembly: InternalsVisibleTo("InventoryContainerSorter")]

namespace InventoryRuleSorter;

// The optional companion owns its config; the editor only offers the tab while it is active.
internal sealed class ContainerOptions
{
    internal static ContainerOptions? Active { get; set; }
    internal ConfigEntry<bool> Reverse { get; }
    internal ConfigEntry<KeyCode> Key { get; }

    internal ContainerOptions(ConfigFile config)
    {
        Reverse = config.Bind("Container", "Reverse", false, "Reverse the entire sorted container view.");
        Key = config.Bind("Container", "SortKey", KeyCode.None, "Sort the open container. None disables the shortcut.");
    }
}
