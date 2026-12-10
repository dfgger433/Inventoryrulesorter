using System;
using System.Collections.Generic;

namespace InventoryRuleSorter;

/// <summary>Indexes solid input slots from the game's finalized recipe list, including injected recipes.</summary>
internal sealed class RecipeRoleIndex
{
    private readonly Dictionary<string, CraftingRole> specific = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(float Amount, string? IgnoredId, CraftingRole Role)>> byQuality = new(StringComparer.Ordinal);

    internal RecipeRoleIndex(List<Recipe> recipes)
    {
        foreach (var recipe in recipes)
        {
            if (recipe?.items == null) continue;
            foreach (var slot in recipe.items)
            {
                if (slot == null || slot.isLiquid) continue;
                var role = slot.destroyItem ? CraftingRole.Material : CraftingRole.Tool;
                if (slot.specific)
                {
                    if (string.IsNullOrEmpty(slot.specificId) || slot.specificId == slot.ignoredId) continue;
                    specific.TryGetValue(slot.specificId, out var previous);
                    specific[slot.specificId] = previous | role;
                }
                else if (slot.quality?.id is string id && id.Length != 0)
                {
                    if (!byQuality.TryGetValue(id, out var slots)) byQuality.Add(id, slots = new());
                    slots.Add((slot.quality.amount, slot.ignoredId, role));
                }
            }
        }
    }

    // RecipeItem matches the raw IDs with ==. The public snapshot intentionally normalizes quality IDs.
    internal CraftingRole GetRoles(string itemId, List<CraftingQuality>? qualities)
    {
        specific.TryGetValue(itemId, out var roles);
        if (qualities == null) return roles;
        foreach (var quality in qualities)
        {
            if (quality?.id == null || !byQuality.TryGetValue(quality.id, out var slots)) continue;
            foreach (var slot in slots)
            {
                if (itemId != slot.IgnoredId && quality.amount >= slot.Amount) roles |= slot.Role;
                if (roles == (CraftingRole.Tool | CraftingRole.Material)) return roles;
            }
        }
        return roles;
    }
}
