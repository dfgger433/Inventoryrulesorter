#if INCLUDE_SORT_PREVIEW
using UnityEngine;

namespace InventoryRuleSorter;

// The preview callback supplies these rows in engine sort order.
internal sealed class SortPreviewEntry
{
    internal ItemInfo Item { get; }

    internal SortPreviewEntry(ItemInfo item, Sprite? icon)
    {
        Item = item;
        Icon = icon;
    }

    internal string Id => Item.Id;
    internal string Name => Item.Name;
    internal Sprite? Icon { get; }
}
#endif
