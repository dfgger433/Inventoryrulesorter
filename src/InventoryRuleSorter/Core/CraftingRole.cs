using System;

namespace InventoryRuleSorter;

/// <summary>Uses of an item definition in the solid input slots of loaded recipes.</summary>
[Flags]
public enum CraftingRole
{
    /// <summary>No solid input slot accepts this item.</summary>
    None = 0,
    /// <summary>A matching slot retains the item but may reduce its condition.</summary>
    Tool = 1,
    /// <summary>A matching slot consumes the item.</summary>
    Material = 2,
    /// <summary>The item is an output of a loaded recipe.</summary>
    Product = 4,
}
