#if INCLUDE_SORT_PREVIEW
using UnityEngine;

namespace InventoryRuleSorter;

// The preview callback supplies these rows in engine sort order.
internal sealed class SortPreviewEntry
{
    internal SortPreviewEntry(string id, string name, Sprite? icon = null, string? metadata = null)
    {
        Id = id;
        Name = name;
        Icon = icon;
        Metadata = metadata;
    }

    internal string Id { get; }
    internal string Name { get; }
    internal Sprite? Icon { get; }
    internal string? Metadata { get; }
}
#endif
