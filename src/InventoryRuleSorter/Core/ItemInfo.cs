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
            : this(id, name, modName, isVanilla, category, equipmentSlot, weight, value, condition,
                count, registryOrder, modId, tags, wearable, craftingQualities, null, null, null, null, null, null, null, null, null)
        {
        }

        private ItemInfo(string? id, string? name, string? modName, bool isVanilla, string? category,
            string? equipmentSlot, double? weight, int? value, double? condition, int? count, int? registryOrder,
            string? modId, IEnumerable<string>? tags, bool? wearable, IEnumerable<KeyValuePair<string, double>>? craftingQualities,
            int? ammoRounds, int? ammoMaxRounds, string? ammoType, double? batteryCharge, double? batteryMaxCharge,
            string? batteryType, double? liquidTotal, double? liquidCapacity,
            IEnumerable<KeyValuePair<string, double>>? liquidContents)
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
            AmmoRounds = ammoRounds;
            AmmoMaxRounds = ammoMaxRounds;
            AmmoType = ammoType ?? string.Empty;
            BatteryCharge = FiniteOrMissing(batteryCharge);
            BatteryMaxCharge = FiniteOrMissing(batteryMaxCharge);
            BatteryType = batteryType ?? string.Empty;
            LiquidContents = SnapshotLiquids(liquidContents);
            LiquidTypeIds = LiquidContents.Count == 0 ? Array.Empty<string>() :
                Array.AsReadOnly(LiquidContents.Keys.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray());
            LiquidTotal = FiniteOrMissing(liquidTotal ?? (liquidContents == null ? null : LiquidContents.Values.Sum()));
            LiquidCapacity = FiniteOrMissing(liquidCapacity);
        }
        /// <summary>Gets the game's item identifier.</summary>
        public string Id { get; }

        /// <summary>Gets the item's display name.</summary>
        public string Name { get; }

        /// <summary>Gets the inventory sprite's asset name, or an empty string if unavailable.</summary>
        public string IconName { get; private set; } = string.Empty;

        /// <summary>Gets the width-to-height ratio of the sprite rect, if available.</summary>
        public double? IconAspect { get; private set; }

        /// <summary>Gets the coarse opaque silhouette of an equipment sprite, or empty if unavailable.</summary>
        public string IconShape { get; private set; } = string.Empty;

        /// <summary>Gets the game's wear-layer sorting offset, if an equipment definition supplied it.</summary>
        public int? WearableVisualOffset { get; private set; }

        /// <summary>Returns a snapshot with its definition's clothing draw layer.</summary>
        /// <param name="offset">Native wear-layer offset; null if unknown.</param>
        /// <returns>The snapshot with the given equipment metadata.</returns>
        public ItemInfo WithWearableVisualOffset(int? offset)
        {
            if (WearableVisualOffset == offset) return this;
            var copy = (ItemInfo)MemberwiseClone();
            copy.WearableVisualOffset = offset;
            return copy;
        }

        /// <summary>Creates a snapshot with the supplied sprite metadata and all other metadata preserved.</summary>
        /// <param name="name">The sprite asset's name, if available.</param>
        /// <param name="aspect">The width of the sprite rect divided by its height, if available.</param>
        /// <returns>A snapshot containing the supplied icon metadata.</returns>
        public ItemInfo WithIcon(string? name, double? aspect) => WithIcon(name, aspect, null);

        /// <summary>Creates a snapshot of the sprite metadata and measured opaque silhouette.</summary>
        /// <param name="name">Sprite asset name, if known.</param>
        /// <param name="aspect">Aspect ratio of the sprite rect, if known.</param>
        /// <param name="shape">Equipment silhouette class, if measured.</param>
        /// <returns>A new snapshot with the supplied icon features.</returns>
        public ItemInfo WithIcon(string? name, double? aspect, string? shape)
        {
            var copy = (ItemInfo)MemberwiseClone();
            copy.IconShape = shape?.Trim() ?? string.Empty;
            copy.IconName = name ?? string.Empty;
            copy.IconAspect = aspect > 0 ? FiniteOrMissing(aspect) : null;
            return copy;
        }

        /// <summary>Gets the stable source mod identifier.</summary>
        public string ModId { get; }

        /// <summary>Gets the item's tags.</summary>
        public IReadOnlyList<string> Tags { get; }

        /// <summary>Gets the crafting quality amounts indexed by case-insensitive quality ID.</summary>
        public IReadOnlyDictionary<string, double> CraftingQualities { get; }

        internal MaterialFamily? MaterialGrouping { get; private set; }
        internal MaterialFamily? FirstTierMaterial { get; private set; }
        internal string? MaterialDependencyGroup { get; private set; }
        internal bool IsRecipeMaterial { get; private set; }
        internal int? MaterialTier { get; private set; }
        internal bool IsBatteryUpgrade { get; private set; }
        private IEnumerable<string>? consumedBy;
        internal IEnumerable<string> RecipeConsumers => consumedBy ??
            recipes?.Where(pair => (pair.Value & CraftingRole.Material) != 0).Select(pair => pair.Key)
            ?? Enumerable.Empty<string>();

        internal ItemInfo WithMaterialFamily(MaterialFamily? family, MaterialFamily? firstTier = null,
            (bool IsMaterial, int? Level) tier = default, string? dependencyGroup = null,
            IEnumerable<string>? consumers = null, bool isBatteryUpgrade = false)
        {
            var copy = (ItemInfo)MemberwiseClone();
            copy.consumedBy = consumers;
            copy.IsBatteryUpgrade = isBatteryUpgrade;
            copy.MaterialGrouping = family;
            copy.FirstTierMaterial = firstTier;
            copy.MaterialDependencyGroup = dependencyGroup;
            (copy.IsRecipeMaterial, copy.MaterialTier) = tier;
            return copy;
        }

        private CraftingRole? craftingRoles;
        private IReadOnlyDictionary<string, CraftingRole>? recipes;

        /// <summary>Creates a snapshot with recipe result IDs and the item's corresponding roles.</summary>
        /// <param name="associations">Result IDs and roles from the game recipe registry, or null if unavailable.</param>
        /// <returns>A snapshot with immutable recipe associations.</returns>
        public ItemInfo WithRecipeAssociations(IEnumerable<KeyValuePair<string, CraftingRole>>? associations)
        {
            var copy = (ItemInfo)MemberwiseClone();
            if (associations == null) { copy.recipes = null; return copy; }
            var result = new Dictionary<string, CraftingRole>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in associations)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == CraftingRole.None) continue;
                string id = pair.Key.Trim();
                result.TryGetValue(id, out var previous);
                result[id] = previous | pair.Value;
            }
            copy.recipes = new System.Collections.ObjectModel.ReadOnlyDictionary<string, CraftingRole>(result);
            return copy;
        }

        internal bool MatchesRecipe(string? resultId, CraftingRole role)
        {
            if (recipes == null) return false;
            if (resultId != null) return recipes.TryGetValue(resultId, out var roles) && (roles & role) != 0;
            return recipes.Values.Any(roles => (roles & role) != 0);
        }

        /// <summary>Gets the item's solid recipe input roles, or null if recipes have not been read.</summary>
        public CraftingRole? CraftingRoles => craftingRoles;

        /// <summary>Creates a snapshot with the supplied crafting roles and all other metadata preserved.</summary>
        /// <param name="roles">The roles from the recipe registry, or null if the registry is unavailable.</param>
        /// <returns>A new metadata snapshot.</returns>
        public ItemInfo WithCraftingRoles(CraftingRole? roles)
        {
            var copy = (ItemInfo)MemberwiseClone();
            copy.craftingRoles = roles;
            return copy;
        }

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

        /// <summary>Creates a copy with runtime component state supplied by the game adapter.</summary>
        /// <param name="ammoRounds">Loaded ammunition rounds.</param>
        /// <param name="ammoMaxRounds">Maximum ammunition rounds.</param>
        /// <param name="ammoType">Ammunition type ID.</param>
        /// <param name="batteryCharge">Current battery charge.</param>
        /// <param name="batteryMaxCharge">Maximum battery charge.</param>
        /// <param name="batteryType">Battery type ID.</param>
        /// <param name="liquidTotal">Total liquid amount.</param>
        /// <param name="liquidCapacity">Liquid container capacity.</param>
        /// <param name="liquidContents">Liquid IDs and amounts.</param>
        /// <returns>A metadata snapshot containing the supplied runtime state.</returns>
        public ItemInfo WithRuntimeState(int? ammoRounds = null, int? ammoMaxRounds = null, string? ammoType = null,
            double? batteryCharge = null, double? batteryMaxCharge = null, string? batteryType = null,
            double? liquidTotal = null, double? liquidCapacity = null,
            IEnumerable<KeyValuePair<string, double>>? liquidContents = null) =>
            new ItemInfo(Id, Name, ModName, IsVanilla, Category, EquipmentSlot, Weight, Value, Condition, Count,
                RegistryOrder, ModId, Tags, Wearable, CraftingQualities, ammoRounds, ammoMaxRounds, ammoType,
                batteryCharge, batteryMaxCharge, batteryType, liquidTotal, liquidCapacity, liquidContents)
            { craftingRoles = this.craftingRoles, recipes = this.recipes, IconName = this.IconName, IconAspect = this.IconAspect,
                consumedBy = this.consumedBy, IsBatteryUpgrade = this.IsBatteryUpgrade,
                IconShape = this.IconShape, WearableVisualOffset = this.WearableVisualOffset, MaterialGrouping = this.MaterialGrouping,
                FirstTierMaterial = this.FirstTierMaterial, MaterialDependencyGroup = this.MaterialDependencyGroup,
                IsRecipeMaterial = this.IsRecipeMaterial, MaterialTier = this.MaterialTier,
                IsContainer = this.IsContainer, ContainerCapacity = this.ContainerCapacity,
                // NEI also supplies contents for liquid rows and empty lists for non-vessel mod definitions.
                IsLiquidContainer = this.IsLiquidContainer || (FiniteOrMissing(liquidCapacity) > 0 && CanGroupAsLiquidContainer()),
                LiquidCapacity = liquidCapacity.HasValue ? FiniteOrMissing(liquidCapacity) : this.LiquidCapacity };

        /// <summary>Gets whether the item belongs to the solid storage group.</summary>
        internal bool IsContainer { get; private set; }

        internal bool IsVanillaMiniFleshRebuilder => IsVanilla && Id.Equals("minifleshrebuilder", StringComparison.OrdinalIgnoreCase);
        internal bool IsVanillaCerealBowl => IsVanilla && Id.Equals("bowlofcereal", StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets the total weight the solid-storage component can hold, in kilograms.</summary>
        internal double? ContainerCapacity { get; private set; }

        /// <summary>Gets whether the item is a liquid container, even if it is empty.</summary>
        internal bool IsLiquidContainer { get; private set; }

        private bool CanGroupAsLiquidContainer()
        {
            // The cereal bowl and medicines have liquid data but are grouped by their use.
            if (IsVanillaCerealBowl) return false;
            if (Category.Trim().ToLowerInvariant() is "liquid" or "drug" or "medical" or "medicine" or "modstim") return false;
            if (Tags.Contains("medicine", StringComparer.OrdinalIgnoreCase) || Tags.Contains("drug", StringComparer.OrdinalIgnoreCase))
                return false;
            return VanillaVisualGroups.Find(this) is not (VanillaVisualGroups.Injectors or VanillaVisualGroups.Medication);
        }

        /// <summary>Returns a snapshot with the item's storage capabilities.</summary>
        /// <param name="isContainer">Whether the item has a solid-storage component.</param>
        /// <param name="containerCapacity">Maximum storage weight in kilograms, or null if unknown.</param>
        /// <param name="isLiquidContainer">Whether the item can hold liquids.</param>
        /// <param name="liquidCapacity">Maximum liquid capacity in milliliters, or null if unknown.</param>
        /// <returns>A snapshot with the supplied storage capabilities.</returns>
        public ItemInfo WithContainerInfo(bool isContainer, double? containerCapacity, bool isLiquidContainer, double? liquidCapacity)
        {
            var copy = (ItemInfo)MemberwiseClone();
            // The rebuilder has an internal input slot, not general-purpose storage.
            copy.IsContainer = isContainer && !IsVanillaMiniFleshRebuilder;
            copy.ContainerCapacity = isContainer && containerCapacity >= 0 ? FiniteOrMissing(containerCapacity) : null;
            copy.IsLiquidContainer = isLiquidContainer && CanGroupAsLiquidContainer();
            copy.LiquidCapacity = isLiquidContainer && liquidCapacity >= 0 ? FiniteOrMissing(liquidCapacity) : null;
            return copy;
        }

        /// <summary>Gets the item's position in the source registry, if available.</summary>
        public int? RegistryOrder { get; }

        /// <summary>Gets loaded ammunition rounds, if this item is an ammunition component.</summary>
        public int? AmmoRounds { get; }

        /// <summary>Gets the maximum ammunition rounds, if available.</summary>
        public int? AmmoMaxRounds { get; }

        /// <summary>Gets the ammunition type identifier, if available.</summary>
        public string AmmoType { get; }

        /// <summary>Gets the current battery charge in charge units, if available.</summary>
        public double? BatteryCharge { get; }

        /// <summary>Gets the maximum battery charge in charge units, if available.</summary>
        public double? BatteryMaxCharge { get; }

        /// <summary>Gets the battery type identifier, if available.</summary>
        public string BatteryType { get; }

        /// <summary>Gets the total liquid amount in a container, if available.</summary>
        public double? LiquidTotal { get; }

        /// <summary>Gets the liquid container capacity, if available.</summary>
        public double? LiquidCapacity { get; private set; }

        /// <summary>Gets liquid IDs and amounts currently in a container.</summary>
        public IReadOnlyDictionary<string, double> LiquidContents { get; }

        /// <summary>Gets the distinct crafting quality IDs of the contained liquids in canonical order.</summary>
        public IReadOnlyList<string> LiquidQualities { get; private set; } = Array.Empty<string>();

        internal IReadOnlyList<string> LiquidTypeIds { get; }

        /// <summary>Returns a snapshot with the qualities of its current positive-volume liquid components.</summary>
        /// <param name="resolve">Looks up quality IDs for one liquid ID. A null or empty result means no known quality.</param>
        /// <returns>Item metadata with the resolved qualities, independent of subsequent registry changes.</returns>
        public ItemInfo WithLiquidQualities(Func<string, IEnumerable<string>?> resolve)
        {
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            if (LiquidTypeIds.Count == 0) return this;
            var qualities = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string liquidId in LiquidTypeIds)
            {
                var ids = resolve(liquidId);
                if (ids == null) continue;
                foreach (string id in ids)
                    if (!string.IsNullOrWhiteSpace(id)) qualities.Add(id.Trim());
            }
            var copy = (ItemInfo)MemberwiseClone();
            copy.LiquidQualities = Array.AsReadOnly(qualities.ToArray());
            return copy;
        }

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

        private static IReadOnlyDictionary<string, double> SnapshotLiquids(IEnumerable<KeyValuePair<string, double>>? contents)
        {
            if (contents == null) return EmptyQualities;
            var amounts = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in contents)
            {
                if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value <= 0 || !FiniteOrMissing(entry.Value).HasValue) continue;
                string id = entry.Key.Trim();
                amounts.TryGetValue(id, out double previous);
                if (FiniteOrMissing(previous + entry.Value) is double total) amounts[id] = total;
            }
            return amounts.Count == 0 ? EmptyQualities : new System.Collections.ObjectModel.ReadOnlyDictionary<string, double>(amounts);
        }

        private static double? FiniteOrMissing(double? value) =>
            value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
                ? value
                : null;
    }
}
