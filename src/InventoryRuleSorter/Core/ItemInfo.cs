#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter
{
    /// <summary>Immutable metadata used to compare an inventory item.</summary>
    public sealed class ItemInfo
    {
        /// <summary>Creates a snapshot of the metadata available for an item.</summary>
        /// <param name="id">The game's item identifier.</param>
        /// <param name="name">The item's display name.</param>
        /// <param name="modName">The name or ID of the mod that supplied the item, if known.</param>
        /// <param name="isVanilla">Whether the metadata provider identifies this as a base-game item.</param>
        /// <param name="category">The game's item category, if known.</param>
        /// <param name="equipmentSlot">The equipment slot ID, if applicable.</param>
        /// <param name="weight">The item weight, if available.</param>
        /// <param name="value">The item value, if available.</param>
        /// <param name="condition">The item instance's current condition, if available.</param>
        /// <param name="count">The number of items in the stack or group, if available.</param>
        /// <param name="registryOrder">The item's position in the source registry, if available.</param>
        /// <param name="modId">The stable source mod ID, if known.</param>
        /// <param name="tags">The item's tags, if available.</param>
        /// <param name="wearable">Whether the item can be equipped, if known.</param>
        /// <param name="craftingQualities">Quality IDs and amounts, if available.</param>
        public ItemInfo(
            string? id,
            string? name,
            string? modName,
            bool isVanilla,
            string? category,
            string? equipmentSlot,
            double? weight = null,
            int? value = null,
            double? condition = null,
            int? count = null,
            int? registryOrder = null,
            string? modId = null,
            IEnumerable<string>? tags = null,
            bool? wearable = null,
            IEnumerable<KeyValuePair<string, double>>? craftingQualities = null)
        {
            CraftingQualities = SnapshotQualities(craftingQualities);
            ModId = modId ?? string.Empty;
            Tags = Array.AsReadOnly(tags?.Where(tag => !string.IsNullOrWhiteSpace(tag)).Select(tag => tag.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? Array.Empty<string>());
            Wearable = wearable;
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            ModName = modName ?? string.Empty;
            IsVanilla = isVanilla;
            Category = category ?? string.Empty;
            EquipmentSlot = equipmentSlot ?? string.Empty;
            Weight = FiniteOrMissing(weight);
            Value = value;
            Condition = FiniteOrMissing(condition);
            Count = count;
            RegistryOrder = registryOrder;
        }
        /// <summary>Gets the game's item identifier.</summary>
        public string Id { get; }

        /// <summary>Gets the item's display name.</summary>
        public string Name { get; }

        /// <summary>Gets the stable source mod identifier.</summary>
        public string ModId { get; }

        /// <summary>Gets the item's tags.</summary>
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Gets the crafting quality amounts indexed by case-insensitive quality ID.</summary>
        public IReadOnlyDictionary<string, double> CraftingQualities { get; }

        /// <summary>Gets whether the item is wearable, if known.</summary>
        public bool? Wearable { get; }

        /// <summary>Gets the item's source mod name or ID.</summary>
        public string ModName { get; }

        /// <summary>Gets a value indicating whether the item is from the base game.</summary>
        public bool IsVanilla { get; }

        /// <summary>Gets the item's category.</summary>
        public string Category { get; }

        /// <summary>Gets the item's equipment slot ID.</summary>
        public string EquipmentSlot { get; }

        /// <summary>Gets the item weight, if available.</summary>
        public double? Weight { get; }

        /// <summary>Gets the item value, if available.</summary>
        public int? Value { get; }

        /// <summary>Gets the item instance's current condition, if available.</summary>
        public double? Condition { get; }

        /// <summary>Gets the stack or group count, if available.</summary>
        public int? Count { get; }

        /// <summary>Gets the item's position in the source registry, if available.</summary>
        public int? RegistryOrder { get; }

        private static readonly IReadOnlyDictionary<string, double> EmptyQualities =
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, double>(new Dictionary<string, double>());

        private static IReadOnlyDictionary<string, double> SnapshotQualities(IEnumerable<KeyValuePair<string, double>>? qualities)
        {
            if (qualities == null) return EmptyQualities;

            var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var quality in qualities)
            {
                if (string.IsNullOrWhiteSpace(quality.Key) || !FiniteOrMissing(quality.Value).HasValue) continue;
                string id = quality.Key.Trim();
                if (!result.TryGetValue(id, out double previous) || quality.Value > previous)
                    result[id] = quality.Value;
            }
            return result.Count == 0 ? EmptyQualities : new System.Collections.ObjectModel.ReadOnlyDictionary<string, double>(result);
        }

        private static double? FiniteOrMissing(double? value) =>
            value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
                ? value
                : null;
    }
}
