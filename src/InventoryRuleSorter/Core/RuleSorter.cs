#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter
{
    /// <summary>Compares and sorts inventory metadata using explicitly supplied profiles.</summary>
    public static class RuleSorter
    {
        /// <summary>Sorts inventory metadata without mutating the source.</summary>
        /// <param name="items">The item metadata to sort.</param>
        /// <param name="profile">The rules to apply, from highest to lowest priority.</param>
        /// <returns>A read-only sorted snapshot. Items that compare equal keep their input order.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="items"/> or <paramref name="profile"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="items"/> contains null metadata.</exception>
        public static IReadOnlyList<ItemInfo> Sort(IEnumerable<ItemInfo> items, SortProfile profile) =>
            Sort(items, item => item, profile);

        /// <summary>Sorts caller-owned items using projected inventory metadata without mutating the source.</summary>
        /// <typeparam name="T">The caller's item type.</typeparam>
        /// <param name="items">The items to sort.</param>
        /// <param name="projection">A function that produces a non-null metadata snapshot, called once per item.</param>
        /// <param name="profile">The rules to apply, from highest to lowest priority.</param>
        /// <returns>A read-only sorted snapshot containing the original items. Ties retain their input order.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="projection"/> produces null metadata.</exception>
        public static IReadOnlyList<T> Sort<T>(IEnumerable<T> items, Func<T, ItemInfo> projection, SortProfile profile)
        {
            if (items is null)
                throw new ArgumentNullException(nameof(items));
            if (projection is null)
                throw new ArgumentNullException(nameof(projection));

            if (profile is null)
                throw new ArgumentNullException(nameof(profile));

            var entries = items.Select(item => (Item: item, Info: projection(item)
                ?? throw new ArgumentException("Every item must have metadata.", nameof(projection))));
            IComparer<ItemInfo> comparer;
            if (profile.NeedsInputOrder)
            {
                // Capture the caller's order before any comparisons. Projections may read live game state.
                var snapshot = entries.ToArray();
                comparer = CreateComparer(profile, snapshot.Select(entry => entry.Info));
                entries = snapshot;
            }
            else comparer = CreateComparer(profile);

            var ordered = entries.OrderBy(entry => entry.Info, comparer).ToArray();
            if (SortDebugLogger.Enabled)
                SortDebugLogger.LogSort(profile, Array.ConvertAll(ordered, entry => entry.Info));
            return Array.AsReadOnly(Array.ConvertAll(ordered, entry => entry.Item));
        }

        /// <summary>Creates a comparer for external use with caller-defined sorting and tie-breakers.</summary>
        /// <remarks>Without a reference sequence, IdCluster and IdSimilarity use case-insensitive ID order.
        /// Supply the input snapshots to the two-argument overload to reproduce Sort's contextual ranks.
        /// Without them VisualSimilarity contributes no ordering.</remarks>
        /// <param name="profile">The rules to capture in the comparer.</param>
        /// <returns>A comparer that returns zero for ties and places missing values after known values in either direction.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="profile"/> is null.</exception>
        public static IComparer<ItemInfo> CreateComparer(SortProfile profile)
        {
            if (profile is null)
                throw new ArgumentNullException(nameof(profile));

            return Comparer<ItemInfo>.Create((left, right) => Compare(left, right, profile, profile.Rules.Count));
        }

        /// <summary>Captures first-seen or similarity-based ID cluster ranks for a particular input order.</summary>
        /// <param name="profile">The ordered sorting stages.</param>
        /// <param name="inputOrder">The metadata in its original order. Within each prefix tie, IDs absent
        /// from this sequence follow the ranked IDs in ID order. Missing IDs always come last.</param>
        /// <returns>A comparer suitable for a stable sort of the supplied items.</returns>
        public static IComparer<ItemInfo> CreateComparer(SortProfile profile, IEnumerable<ItemInfo> inputOrder)
        {
            if (profile is null) throw new ArgumentNullException(nameof(profile));
            if (inputOrder is null) throw new ArgumentNullException(nameof(inputOrder));
            if (!profile.NeedsInputOrder) return CreateComparer(profile);
            var items = inputOrder.ToArray();
            if (Array.Exists(items, item => item == null))
                throw new ArgumentException("Every item must have metadata.", nameof(inputOrder));
            var stages = new Comparison<ItemInfo>?[profile.Rules.Count];
            bool idsRanked = false;
            for (int i = 0; i < stages.Length; i++)
            {
                var rule = profile.Rules[i];
                if (rule.Kind != RuleKind.VisualSimilarity && (!rule.UsesIdRanks || idsRanked)) continue;
                int prefixLength = i;
                var prefix = Comparer<ItemInfo>.Create((a, b) => Compare(a, b, profile, prefixLength, stages));
                // GroupBy would need hashes consistent with arbitrary earlier stages.
                var ties = new SortedDictionary<ItemInfo, List<ItemInfo>>(prefix);
                foreach (var item in items)
                {
                    if (!ties.TryGetValue(item, out var group)) ties.Add(item, group = new List<ItemInfo>());
                    group.Add(item);
                }
                if (rule.Kind == RuleKind.VisualSimilarity)
                {
                    var ranks = new Dictionary<ItemInfo, (VisualClassification Group, int Path)>();
                    foreach (var group in ties.Values) VisualPath.Rank(group, rule.Distance!, profile, ranks, rule.Descending);
                    stages[i] = (a, b) =>
                    {
                        if (!ranks.TryGetValue(a, out var left)) left = (VisualClassification.From(a, rule.Distance, profile), int.MaxValue);
                        if (!ranks.TryGetValue(b, out var right)) right = (VisualClassification.From(b, rule.Distance, profile), int.MaxValue);
                        int order = left.Group.CompareTo(right.Group);
                        if (order != 0) return order;
                        bool reversePath = rule.Descending && !(left.Group.UsesRecipeOrder && rule.Distance!.HasItemClassifier);
                        return CompareRank(left.Path, right.Path, reversePath);
                    };
                }
                else
                {
                    var clusters = new SortedDictionary<ItemInfo, Dictionary<string, int>>(prefix);
                    foreach (var pair in ties)
                    {
                        var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        foreach (var item in pair.Value)
                            if (!string.IsNullOrWhiteSpace(item.Id)) ranks.TryAdd(item.Id, ranks.Count);
                        if (rule.Kind == RuleKind.IdSimilarity) IdSimilarityRanks.Reorder(ranks);
                        clusters.Add(pair.Key, ranks);
                    }
                    stages[i] = (a, b) => CompareCluster(a, b, rule.Descending, clusters);
                    idsRanked = true;
                }
            }
            return Comparer<ItemInfo>.Create((a, b) => Compare(a, b, profile, stages.Length, stages));
        }

        private static int Compare(ItemInfo? left, ItemInfo? right, SortProfile profile, int stageCount,
            Comparison<ItemInfo>?[]? stages = null)
        {
            if (ReferenceEquals(left, right))
                return 0;
            if (left is null)
                return 1;
            if (right is null)
                return -1;

            for (int i = 0; i < stageCount; i++)
            {
                var rule = profile.Rules[i];
                int comparison = stages?[i] is Comparison<ItemInfo> captured ? captured(left, right)
                    : rule.UsesIdRanks ? CompareCluster(left, right, rule.Descending, null)
                    : rule.Kind == RuleKind.VisualSimilarity ? 0
                    : CompareRule(left, right, rule, profile);
                if (comparison != 0)
                    return comparison;
            }

            return 0;
        }

        private static int CompareRule(ItemInfo left, ItemInfo right, SortRule rule, SortProfile profile)
        {
            bool descending = rule.Descending;
            return rule.Kind switch
            {
                RuleKind.Category => CompareText(left.Category, right.Category, rule),
                RuleKind.EquipmentSlot => CompareText(left.EquipmentSlot, right.EquipmentSlot, rule),
                RuleKind.ModName => CompareMod(left, right, rule),
                RuleKind.Name => CompareText(left.Name, right.Name, rule),
                RuleKind.Id => CompareText(left.Id, right.Id, rule),
                RuleKind.Weight => CompareNumber(left.Weight, right.Weight, descending),
                RuleKind.Value => CompareNumber(left.Value, right.Value, descending),
                RuleKind.Condition => CompareNumber(left.Condition, right.Condition, descending),
                RuleKind.Count => CompareNumber(left.Count, right.Count, descending),
                RuleKind.RegistryOrder => CompareNumber(left.RegistryOrder, right.RegistryOrder, descending),
                RuleKind.Group => CompareRank(rule.GroupRank(left, profile), rule.GroupRank(right, profile), descending),
                RuleKind.AmmoRounds => CompareNumber(left.AmmoRounds, right.AmmoRounds, descending),
                RuleKind.AmmoMaxRounds => CompareNumber(left.AmmoMaxRounds, right.AmmoMaxRounds, descending),
                RuleKind.BatteryCharge => CompareNumber(left.BatteryCharge, right.BatteryCharge, descending),
                RuleKind.BatteryMaxCharge => CompareNumber(left.BatteryMaxCharge, right.BatteryMaxCharge, descending),
                RuleKind.LiquidTotal => CompareNumber(left.LiquidTotal, right.LiquidTotal, descending),
                RuleKind.LiquidCapacity => CompareNumber(left.LiquidCapacity, right.LiquidCapacity, descending),
                RuleKind.LiquidContents => CompareLiquidContents(left, right, descending),
                RuleKind.MaterialRecipe => MaterialFamily.Compare(left.MaterialGrouping, right.MaterialGrouping, rule),
                RuleKind.ContainerGroup => left.IsContainer != right.IsContainer ? right.IsContainer.CompareTo(left.IsContainer) :
                    left.IsContainer ? CompareNumber(left.ContainerCapacity, right.ContainerCapacity, descending) : 0,
                RuleKind.LiquidContainerGroup => CompareLiquidContainers(left, right, descending),
                _ => throw new InvalidOperationException("Unknown inventory sort rule kind.")
            };
        }

        private static int CompareCluster(ItemInfo left, ItemInfo right, bool descending,
            SortedDictionary<ItemInfo, Dictionary<string, int>>? clusters)
        {
            var ids = StringComparer.OrdinalIgnoreCase;
            if (ids.Equals(left.Id, right.Id)) return 0;
            bool leftMissing = string.IsNullOrWhiteSpace(left.Id), rightMissing = string.IsNullOrWhiteSpace(right.Id);
            if (leftMissing || rightMissing) return leftMissing.CompareTo(rightMissing);
            if (clusters != null && clusters.TryGetValue(left, out var ranks))
            {
                int leftRank = ranks.TryGetValue(left.Id, out int a) ? a : int.MaxValue;
                int rightRank = ranks.TryGetValue(right.Id, out int b) ? b : int.MaxValue;
                int order = CompareRank(leftRank, rightRank, descending);
                if (order != 0) return order;
            }
            return descending ? ids.Compare(right.Id, left.Id) : ids.Compare(left.Id, right.Id);
        }

        private static int CompareLiquidContainers(ItemInfo left, ItemInfo right, bool descending)
        {
            if (left.IsLiquidContainer != right.IsLiquidContainer) return right.IsLiquidContainer.CompareTo(left.IsLiquidContainer);
            if (!left.IsLiquidContainer) return 0;
            int capacity = CompareNumber(left.LiquidCapacity, right.LiquidCapacity, descending);
            if (capacity != 0) return capacity;
            int amount = CompareNumber(left.LiquidTotal, right.LiquidTotal, descending);
            return amount != 0 ? amount : CompareIds(left.LiquidTypeIds, right.LiquidTypeIds);
        }

        internal static int CompareLiquidContents(ItemInfo left, ItemInfo right, bool descending)
        {
            int state = LiquidStateRank(left).CompareTo(LiquidStateRank(right));
            if (state != 0) return state;
            if (descending) (left, right) = (right, left);
            int quality = CompareIds(left.LiquidQualities, right.LiquidQualities);
            return quality != 0 ? quality : CompareIds(left.LiquidTypeIds, right.LiquidTypeIds);
        }

        private static int LiquidStateRank(ItemInfo item)
        {
            if (item.LiquidQualities.Count > 0) return 0;
            if (item.LiquidTypeIds.Count > 0) return 1;
            return item.LiquidTotal == 0 ? 2 : 3;
        }

        private static int CompareIds(IReadOnlyList<string> left, IReadOnlyList<string> right)
        {
            for (int i = 0; i < Math.Min(left.Count, right.Count); i++)
            {
                int comparison = StringComparer.OrdinalIgnoreCase.Compare(left[i], right[i]);
                if (comparison != 0) return comparison;
            }
            return left.Count.CompareTo(right.Count);
        }

        private static int CompareMod(ItemInfo left, ItemInfo right, SortRule rule)
        {
            if (left.IsVanilla || right.IsVanilla)
                return right.IsVanilla.CompareTo(left.IsVanilla);

            int rank = CompareRank(rule.Rank(left.ModId), rule.Rank(right.ModId), rule.Descending);
            if (rank != 0) return rank;
            int name = CompareText(left.ModName, right.ModName, rule);
            return name != 0 ? name : CompareText(left.ModId, right.ModId, rule);
        }

        private static int CompareRank(int left, int right, bool descending)
        {
            if (left == right) return 0;
            if (left == int.MaxValue || right == int.MaxValue) return left.CompareTo(right);
            return descending ? right.CompareTo(left) : left.CompareTo(right);
        }

        private static int CompareText(string left, string right, SortRule rule)
        {
            bool leftMissing = string.IsNullOrWhiteSpace(left);
            bool rightMissing = string.IsNullOrWhiteSpace(right);
            if (leftMissing || rightMissing)
                return leftMissing.CompareTo(rightMissing);

            int rank = CompareRank(rule.Rank(left), rule.Rank(right), rule.Descending);
            if (rank != 0) return rank;
            return rule.Descending
                ? StringComparer.OrdinalIgnoreCase.Compare(right, left)
                : StringComparer.OrdinalIgnoreCase.Compare(left, right);
        }

        private static int CompareNumber<T>(T? left, T? right, bool descending) where T : struct, IComparable<T>
        {
            if (!left.HasValue || !right.HasValue)
                return right.HasValue.CompareTo(left.HasValue);

            return descending ? right.Value.CompareTo(left.Value) : left.Value.CompareTo(right.Value);
        }
    }
}
