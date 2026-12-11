using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter;

/// <summary>Indexes outputs and solid input slots from the game's finalized recipe list.</summary>
internal sealed class RecipeRoleIndex
{
    private readonly Dictionary<string, List<(CraftingRole Role, string? Result)>> specific = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(float Amount, string? IgnoredId, CraftingRole Role, string? Result)>> byQuality = new(StringComparer.Ordinal);
    private readonly HashSet<string> products = new(StringComparer.Ordinal);

    internal RecipeRoleIndex(List<Recipe> recipes)
    {
        foreach (var recipe in recipes)
        {
            if (recipe == null) continue;
            string? result = recipe.result?.id;
            if (string.IsNullOrWhiteSpace(result)) result = null;
            if (result != null && !recipe.result!.isLiquid) products.Add(result);
            if (recipe.items == null) continue;
            foreach (var slot in recipe.items)
            {
                if (slot == null || slot.isLiquid) continue;
                var role = slot.destroyItem ? CraftingRole.Material : CraftingRole.Tool;
                if (slot.specific)
                {
                    if (string.IsNullOrEmpty(slot.specificId) || slot.specificId == slot.ignoredId) continue;
                    if (!specific.TryGetValue(slot.specificId, out var slots)) specific.Add(slot.specificId, slots = new());
                    slots.Add((role, result));
                }
                else if (slot.quality?.id is string id && id.Length != 0)
                {
                    if (!byQuality.TryGetValue(id, out var slots)) byQuality.Add(id, slots = new());
                    slots.Add((slot.quality.amount, slot.ignoredId, role, result));
                }
            }
        }
    }

    internal CraftingRole GetRoles(string itemId, List<CraftingQuality>? qualities) =>
        Find(itemId, qualities).Aggregate(CraftingRole.None, (roles, slot) => roles | slot.Role);

    internal ItemInfo Apply(ItemInfo item, List<CraftingQuality>? qualities)
    {
        CraftingRole roles = CraftingRole.None;
        var associations = new Dictionary<string, CraftingRole>(StringComparer.OrdinalIgnoreCase);
        if (products.Contains(item.Id)) associations.Add(item.Id, CraftingRole.Product);
        foreach (var slot in Find(item.Id, qualities))
        {
            roles |= slot.Role;
            if (slot.Result == null) continue;
            associations.TryGetValue(slot.Result, out var previous);
            associations[slot.Result] = previous | slot.Role;
        }
        return item.WithCraftingRoles(roles).WithRecipeAssociations(associations);
    }

    // RecipeItem matches the raw IDs with ==. The public snapshot intentionally normalizes quality IDs.
    private IEnumerable<(CraftingRole Role, string? Result)> Find(string itemId, List<CraftingQuality>? qualities)
    {
        if (specific.TryGetValue(itemId, out var slots))
            foreach (var slot in slots) yield return slot;
        if (qualities == null) yield break;
        foreach (var quality in qualities)
        {
            if (quality?.id == null || !byQuality.TryGetValue(quality.id, out var byId)) continue;
            foreach (var slot in byId)
                if (itemId != slot.IgnoredId && quality.amount >= slot.Amount) yield return (slot.Role, slot.Result);
        }
    }
}
