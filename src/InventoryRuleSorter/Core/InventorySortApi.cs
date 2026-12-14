#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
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

        /// <summary>Reads a single JSON rule from a caller-supplied path.</summary>
        /// <remarks>If present, the top-level <c>order</c> must be a signed 32-bit JSON integer.
        /// It controls directory ordering and is not part of the returned rule.</remarks>
        /// <param name="filePath">Absolute path or a path relative to the current working directory.</param>
        /// <returns>The parsed rule. If its display name is blank, the file stem is used.</returns>
        /// <exception cref="IOException">The file could not be read.</exception>
        /// <exception cref="InvalidDataException">The file does not define a valid rule.</exception>
        public static SortRule LoadRuleFile(string filePath) => ProfileStore.ReadRule(filePath);

        /// <summary>Reads JSON rules, per-file custom tags and their scripts.</summary>
        /// <remarks>Rules with a top-level <c>order</c> load first in ascending numeric order.
        /// Ties and rules without an order are sorted by filename, using ordinal comparisons
        /// first ignoring case, then case-sensitively.</remarks>
        /// <param name="directoryPath">Directory containing individual rule files, optional tags/ and scripts/.</param>
        /// <returns>The loaded profile, or an empty profile if the directory is missing or empty.</returns>
        /// <exception cref="IOException">A file could not be read.</exception>
        /// <exception cref="InvalidDataException">A rule or custom tag definition file is invalid.</exception>
        public static SortProfile LoadRuleDirectory(string directoryPath) => ProfileStore.Load(directoryPath);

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
