#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace InventoryRuleSorter;

internal static class SortDebugLogger
{
    private static readonly object Sync = new();
    private static volatile bool enabled;
    private static string? debugDirectory;
    private static Action<string>? warn;
    private static (MaterialRecipeIndex Index, int ItemCount, int RecipeCount)? lastMaterialIndex;

    internal static bool Enabled => enabled;

    internal static void Configure(string? pluginDirectory, bool isEnabled, Action<string>? warnCallback = null)
    {
        lock (Sync)
        {
            debugDirectory = string.IsNullOrWhiteSpace(pluginDirectory)
                ? null
                : Path.Combine(pluginDirectory, "debug");
            warn = warnCallback;
            enabled = isEnabled && debugDirectory != null;
            if (enabled)
                EnsureDirectory();
        }
    }

    internal static void SetEnabled(bool isEnabled)
    {
        lock (Sync)
        {
            enabled = isEnabled && debugDirectory != null;
            if (!enabled) return;
            if (!EnsureDirectory()) return;
            if (lastMaterialIndex is { } cached)
                WriteMaterialIndexLocked(cached.Index, cached.ItemCount, cached.RecipeCount);
        }
    }

    internal static void Reset()
    {
        lock (Sync)
        {
            enabled = false;
            debugDirectory = null;
            warn = null;
            lastMaterialIndex = null;
        }
    }

    internal static void LogMaterialIndex(MaterialRecipeIndex index, int itemCount, int recipeCount)
    {
        if (index is null) return;
        lock (Sync)
        {
            lastMaterialIndex = (index, itemCount, recipeCount);
            if (!enabled || debugDirectory == null) return;
            WriteMaterialIndexLocked(index, itemCount, recipeCount);
        }
    }

    internal static void LogSort(SortProfile profile, IReadOnlyList<ItemInfo> ordered)
    {
        if (!enabled || profile is null || ordered is null) return;
        lock (Sync)
        {
            if (!enabled || debugDirectory == null) return;
            if (!EnsureDirectory()) return;
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"Timestamp: {DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)}");
                sb.AppendLine($"Items: {ordered.Count}");
                sb.AppendLine("Rules:");
                for (int i = 0; i < profile.Rules.Count; i++)
                {
                    var rule = profile.Rules[i];
                    string label = string.IsNullOrWhiteSpace(rule.DisplayName) ? rule.Kind.ToString() : $"{rule.Kind} ({rule.DisplayName})";
                    sb.AppendLine($"  {i + 1}. {label} [{(rule.Descending ? "desc" : "asc")}]");
                }
                var visualRule = profile.Rules.FirstOrDefault(rule => rule.Kind == RuleKind.VisualSimilarity);
                sb.AppendLine("Ordered items:");
                for (int i = 0; i < ordered.Count; i++)
                {
                    var item = ordered[i];
                    string visual = visualRule != null
                        ? VisualClassification.From(item, visualRule.Distance, profile).Key
                        : "-";
                    string depGroup = item.MaterialDependencyGroup ?? "-";
                    string tier = item.MaterialTier.HasValue
                        ? item.MaterialTier.Value.ToString(CultureInfo.InvariantCulture)
                        : "-";
                    sb.AppendLine($"  {i + 1,4}. id={item.Id} | mod={item.ModId} | cat={item.Category} | slot={item.EquipmentSlot} | matGroup={depGroup} | tier={tier} | visual={visual}");
                }
                File.WriteAllText(Path.Combine(debugDirectory, "last-sort.log"), sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                warn?.Invoke($"Could not write sort debug log: {error.Message}");
            }
        }
    }

    private static void WriteMaterialIndexLocked(MaterialRecipeIndex index, int itemCount, int recipeCount)
    {
        if (!EnsureDirectory()) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Timestamp: {DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"Definitions: {itemCount}, Recipes: {recipeCount}");
            sb.AppendLine($"DependencyGroups: {index.DependencyGroups.Count}, Tiers: {index.Tiers.Count}, Diagnostics: {index.DiagnosticLines.Count}");
            sb.AppendLine();
            sb.AppendLine("[DependencyGroups]");
            foreach (var group in index.DependencyGroups
                         .GroupBy(pair => pair.Value, StringComparer.Ordinal)
                         .OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                var members = group.Select(pair => pair.Key)
                    .OrderBy(id => index.Tiers.TryGetValue(id, out int? tier) && tier.HasValue ? tier.Value : int.MaxValue)
                    .ThenBy(id => id, StringComparer.Ordinal)
                    .Select(id => index.Tiers.TryGetValue(id, out int? tier) && tier.HasValue
                        ? $"{id}(T{tier.Value.ToString(CultureInfo.InvariantCulture)})"
                        : id);
                sb.AppendLine($"  {group.Key}: {string.Join(", ", members)}");
            }

            if (index.DiagnosticLines.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("[Diagnostics]");
                foreach (string line in index.DiagnosticLines)
                    sb.AppendLine("  " + line);
            }

            File.WriteAllText(Path.Combine(debugDirectory!, "material-index.log"), sb.ToString(), new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            warn?.Invoke($"Could not write material index debug log: {error.Message}");
        }
    }

    private static bool EnsureDirectory()
    {
        if (debugDirectory == null) return false;
        try
        {
            Directory.CreateDirectory(debugDirectory);
            return true;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            warn?.Invoke($"Could not create debug log directory '{debugDirectory}': {error.Message}");
            return false;
        }
    }
}
