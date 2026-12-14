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
        var fixedGroups = new Dictionary<string, string>(StringComparer.Ordinal);
        var batteries = new HashSet<string>(StringComparer.Ordinal);
        var fiber = new HashSet<string>(StringComparer.Ordinal);
        var byQuality = new Dictionary<string, List<(string Id, float Amount)>>(StringComparer.Ordinal);
        foreach (var (id, category, tags, qualities) in definitions)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            // Only override these items' visual membership, not their ingredients or consumers.
            if (id is "circuitboard" or "lcdscreen") fixedGroups[id] = "rawcopper";
            if (id == "stonefruitclosed") fixedGroups[id] = "stonefruitopen";
            var labels = tags?.Split(',');
            bool HasLabel(string label) => string.Equals(category?.Trim(), label, StringComparison.OrdinalIgnoreCase) ||
                labels?.Any(tag => string.Equals(tag.Trim(), label, StringComparison.OrdinalIgnoreCase)) == true;
            if (HasLabel("material")) declaredMaterials.Add(id);
            if (id == "smallbattery" || HasLabel("battery")) batteries.Add(id);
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
        var tierMaterials = new HashSet<string>(declaredMaterials, StringComparer.Ordinal);
        var graph = new List<MaterialRecipeIndex.Recipe>();
        foreach (var recipe in recipes)
        {
            if (recipe == null || recipe.isRepair || recipe.result == null ||
                recipe.result.amount <= 0 || string.IsNullOrWhiteSpace(recipe.result.id)) continue;
            var slots = new List<string[]>();
            var tierSlots = new List<string[]>();
            if (recipe.items != null)
                foreach (var slot in recipe.items)
                {
                    if (slot == null || slot.isLiquid) continue;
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
                    if (slot.destroyItem && !recipe.result.isLiquid)
                    {
                        materials.UnionWith(ids);
                        slots.Add(ids);
                    }
                    // A retained quality is not a consumed input just because its providers are
                    // tagged as materials (e.g. canvas supplies rippable). Nails deplete stock.
                    if (slot.destroyItem || !slot.specific && slot.quality?.id == "nails" &&
                        ids.Length > 0 && ids.All(declaredMaterials.Contains))
                    {
                        tierMaterials.UnionWith(ids);
                        tierSlots.Add(ids);
                    }
                }
            if (recipe.result.isLiquid) continue;
            string result = recipe.result.id;
            bool materialOutput = declaredMaterials.Contains(result) || recipe.category == Recipes.RecipeCategory.Materials;
            // Insulation counts towards production and ordering but not the wire's family.
            var groupSlots = result == "bundleofwires"
                ? tierSlots.Where(slot => !(slot.Length == 1 && slot[0] == "plasticchunk")).ToList()
                : tierSlots;
            graph.Add(new(result, recipe.result.amount, slots, materialOutput, tierSlots, groupSlots));
            if (result is "smallbattery" or "mediumbattery" or "largebattery") batteries.Add(result);
        }

        var batteryGroup = BatteryGroup(batteries, graph, tierMaterials.Contains("smallbattery"));
        tierMaterials.UnionWith(fixedGroups.Keys);

        // Fiber is a crafting quality with interchangeable providers. Wood scraps start a separate
        // family even though the vanilla game also allows crafting them from fiber.
        var anchors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (fiber.Count > 0) anchors.Add("foliage", fiber.ToArray());
        if (materials.Contains("woodscraps")) anchors.Add("woodscraps", new[] { "woodscraps" });

        // A tailoring recipe can consume a dressing instead of rope for string. Neither that
        // alternate input nor the finished casing belongs to its recipe's visual material family.
        var ungrouped = new HashSet<string>(StringComparer.Ordinal) { "rippeddressing", "casing" };
        return new MaterialRecipeIndex(materials, graph, anchors, tierMaterials, ungrouped, fixedGroups, batteryGroup);
    }

    private static HashSet<string> BatteryGroup(HashSet<string> batteries,
        IEnumerable<MaterialRecipeIndex.Recipe> recipes, bool consumesSmallBattery)
    {
        const string root = "smallbattery";
        var group = new HashSet<string>(StringComparer.Ordinal);
        if (!batteries.Contains(root) && !consumesSmallBattery) return group;

        // Never walk from a battery back to its ingredients, or through a device that uses one.
        var upgrades = recipes.Where(recipe => batteries.Contains(recipe.Result) && recipe.Result != root &&
                recipe.TierSlots.All(slot => slot.Length != 0))
            .SelectMany(recipe => recipe.TierSlots.SelectMany(slot => slot).Select(input => (input, recipe.Result)))
            .ToLookup(edge => edge.input, edge => edge.Result, StringComparer.Ordinal);
        var pending = new Queue<string>();
        group.Add(root);
        pending.Enqueue(root);
        while (pending.Count > 0)
            foreach (string next in upgrades[pending.Dequeue()])
                if (group.Add(next)) pending.Enqueue(next);
        return group;
    }
}
