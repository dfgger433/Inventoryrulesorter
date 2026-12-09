#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace InventoryRuleSorter
{
    /// <summary>Public entry point for querying, replacing, and applying the active inventory sort profile.</summary>
    public static class InventorySortApi
    {
        private static SortProfile _currentProfile = SortProfile.Default;

        /// <summary>Gets or sets the active immutable profile. This property changes in-memory state only.</summary>
        /// <exception cref="ArgumentNullException">The assigned profile is null.</exception>
        public static SortProfile CurrentProfile
        {
            get => Volatile.Read(ref _currentProfile);
            set => Volatile.Write(ref _currentProfile, value ?? throw new ArgumentNullException(nameof(value)));
        }

        /// <summary>Gets the active inventory sort profile.</summary>
        /// <returns>The current immutable profile snapshot.</returns>
        public static SortProfile GetCurrentProfile() => CurrentProfile;

        /// <summary>Replaces the active profile in memory.</summary>
        /// <param name="profile">The profile to use for future sorts.</param>
        /// <exception cref="ArgumentNullException"><paramref name="profile"/> is null.</exception>
        public static void SetCurrentProfile(SortProfile profile) =>
            CurrentProfile = profile ?? throw new ArgumentNullException(nameof(profile));

        /// <summary>Sorts inventory metadata without mutating the source.</summary>
        /// <param name="items">The item metadata to sort.</param>
        /// <param name="profile">The profile to apply, or null to snapshot the active profile.</param>
        /// <returns>A read-only sorted snapshot. Items that compare equal keep their input order.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="items"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="items"/> contains null metadata.</exception>
        public static IReadOnlyList<ItemInfo> Sort(IEnumerable<ItemInfo> items, SortProfile? profile = null) =>
            RuleSorter.Sort(items, profile ?? CurrentProfile);

        /// <summary>Sorts caller-owned items based on projected metadata without mutating the source.</summary>
        /// <typeparam name="T">The caller's item type.</typeparam>
        /// <param name="items">The items to sort.</param>
        /// <param name="projection">A function that produces a non-null metadata snapshot, called once per item.</param>
        /// <param name="profile">The profile to apply, or null to snapshot the active profile.</param>
        /// <returns>A read-only sorted snapshot containing the original items. Ties retain their input order.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="items"/> or <paramref name="projection"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="projection"/> produces null metadata.</exception>
        public static IReadOnlyList<T> Sort<T>(IEnumerable<T> items, Func<T, ItemInfo> projection, SortProfile? profile = null) =>
            RuleSorter.Sort(items, projection, profile ?? CurrentProfile);
    }
}
