using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter;

internal static class GameMaterialRecipes
{
    internal static MaterialRecipeIndex Build(
        IEnumerable<(string Id, string? Category, string? Tags, IEnumerable<CraftingQuality>? Qualities)> definitions,
        IEnumerable<Recipe> recipes)
    {
        var declaredMaterials = new HashSet<string>(StringComparer.Ordinal);
        var fiber = new HashSet<string>(StringComparer.Ordinal);
        var byQuality = new Dictionary<string, List<(string Id, float Amount)>>(StringComparer.Ordinal);
        foreach (var (id, category, tags, qualities) in definitions)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (string.Equals(category?.Trim(), "material", StringComparison.OrdinalIgnoreCase) ||
                tags?.Split(',').Any(tag => string.Equals(tag.Trim(), "material", StringComparison.OrdinalIgnoreCase)) == true)
                declaredMaterials.Add(id);
            if (qualities == null) continue;
            foreach (var quality in qualities)
            {
                if (string.IsNullOrEmpty(quality?.id)) continue;
                if (quality.id == "foliage" && quality.amount > 0) fiber.Add(id);
                if (!byQuality.TryGetValue(quality.id, out var entries)) byQuality.Add(quality.id, entries = new());
                entries.Add((id, quality.amount));
            }
        }

        var materials = new HashSet<string>(declaredMaterials, StringComparer.Ordinal);
        var graph = new List<MaterialRecipeIndex.Recipe>();
        foreach (var recipe in recipes)
        {
            if (recipe == null || recipe.isRepair || recipe.result == null || recipe.result.isLiquid ||
                recipe.result.amount <= 0 || string.IsNullOrWhiteSpace(recipe.result.id)) continue;
            var slots = new List<string[]>();
            if (recipe.items != null)
                foreach (var slot in recipe.items)
                {
                    if (slot == null || slot.isLiquid || !slot.destroyItem) continue;
                    string[] ids = Array.Empty<string>();
                    if (slot.specific)
                    {
                        if (!string.IsNullOrWhiteSpace(slot.specificId) && slot.specificId != slot.ignoredId)
                            ids = new[] { slot.specificId };
                    }
                    else if (!string.IsNullOrEmpty(slot.quality?.id) && byQuality.TryGetValue(slot.quality.id, out var options))
                    {
                        ids = options.Where(option => option.Id != slot.ignoredId && option.Amount >= slot.quality.amount)
                            .Select(option => option.Id).Distinct(StringComparer.Ordinal).ToArray();
                    }
                    if (ids.Length == 0) continue;
                    materials.UnionWith(ids);
                    slots.Add(ids);
                }
            bool materialOutput = declaredMaterials.Contains(recipe.result.id) || recipe.category == Recipes.RecipeCategory.Materials;
            graph.Add(new(recipe.result.id, recipe.result.amount, slots, materialOutput));
        }

        // Fiber is a crafting quality with interchangeable providers. Wood scraps start a separate
        // family even though the vanilla game also allows crafting them from fiber.
        var anchors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (fiber.Count > 0) anchors.Add("foliage", fiber.ToArray());
        if (materials.Contains("woodscraps")) anchors.Add("woodscraps", new[] { "woodscraps" });
        return new MaterialRecipeIndex(materials, graph, anchors);
    }
}
