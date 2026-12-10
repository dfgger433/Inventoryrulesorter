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
            if (profile.IdClusterStage >= 0)
            {
                // Capture the caller's order before any comparisons. Projections may read live game state.
                var snapshot = entries.ToArray();
                comparer = CreateComparer(profile, snapshot.Select(entry => entry.Info));
                entries = snapshot;
            }
            else comparer = CreateComparer(profile);

            return Array.AsReadOnly(entries.OrderBy(entry => entry.Info, comparer).Select(entry => entry.Item).ToArray());
        }

        /// <summary>Creates a comparer for external use with caller-defined sorting and tie-breakers.</summary>
        /// <remarks>Without a reference sequence, IdCluster orders clusters by ID. Supply the input order
        /// to the two-argument overload to reproduce the cluster order used by Sort.</remarks>
        /// <param name="profile">The rules to capture in the comparer.</param>
        /// <returns>A comparer that returns zero for ties and places missing values after known values in either direction.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="profile"/> is null.</exception>
        public static IComparer<ItemInfo> CreateComparer(SortProfile profile)
        {
            if (profile is null)
                throw new ArgumentNullException(nameof(profile));

            return Comparer<ItemInfo>.Create((left, right) => Compare(left, right, profile, profile.Rules.Count));
        }

        /// <summary>Creates a comparer with first-seen ID cluster ranks for a particular input order.</summary>
        /// <param name="profile">The ordered sorting stages.</param>
        /// <param name="inputOrder">The metadata in its original order. Within each prefix tie, IDs absent
        /// from this sequence follow the ranked IDs in ID order. Missing IDs always come last.</param>
        /// <returns>A comparer suitable for a stable sort of the supplied items.</returns>
        public static IComparer<ItemInfo> CreateComparer(SortProfile profile, IEnumerable<ItemInfo> inputOrder)
        {
            if (profile is null) throw new ArgumentNullException(nameof(profile));
            if (inputOrder is null) throw new ArgumentNullException(nameof(inputOrder));
            int stage = profile.IdClusterStage;
            if (stage < 0) return CreateComparer(profile);

            // Items enter the same rank table exactly when all preceding stages compare equal.
            // Subsequent IdCluster stages only see ties with an already equal ID.
            var prefix = Comparer<ItemInfo>.Create((a, b) => Compare(a, b, profile, stage));
            var clusters = new SortedDictionary<ItemInfo, Dictionary<string, int>>(prefix);
            foreach (ItemInfo item in inputOrder)
            {
                if (item == null) throw new ArgumentException("Every item must have metadata.", nameof(inputOrder));
                if (string.IsNullOrWhiteSpace(item.Id)) continue;
                if (!clusters.TryGetValue(item, out var ranks))
                {
                    ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    clusters.Add(item, ranks);
                }
                ranks.TryAdd(item.Id, ranks.Count);
            }
            return Comparer<ItemInfo>.Create((a, b) => Compare(a, b, profile, profile.Rules.Count, clusters));
        }

        private static int Compare(ItemInfo? left, ItemInfo? right, SortProfile profile, int stageCount,
            SortedDictionary<ItemInfo, Dictionary<string, int>>? clusters = null)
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
                int comparison = rule.Kind == RuleKind.IdCluster
                    ? CompareCluster(left, right, rule.Descending, clusters)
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

        private static int CompareLiquidContents(ItemInfo left, ItemInfo right, bool descending)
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
