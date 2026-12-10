using System;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Verifies similarity clustering through the public profile and sorting APIs.</summary>
[TestClass]
public sealed class IdSimilarityTests
{
    private static SortProfile Profile(bool descending = false) => new(new[] { new SortRule(RuleKind.IdSimilarity, descending) });
    private static ItemInfo Stack(string? id, int count = 1, string? category = null) =>
        new(id, name: null, modName: null, isVanilla: true, category, equipmentSlot: null, count: count);

    /// <summary>Shared runs can occur anywhere and may differ in case or include punctuation.</summary>
    [TestMethod]
    [DataRow("gear-left", "GEAR-RIGHT")]
    [DataRow("prefix/a.B-c/post", "other:A.b-C:end")]
    [DataRow("red-battery", "blue-BATTERY")]
    public void SharedRunPullsDistinctIdsTogether(string left, string right)
    {
        var input = new[] { Stack(left), Stack("0000"), Stack(right) };
        var sorted = InventorySortApi.Sort(input, Profile());
        CollectionAssert.AreEqual(new[] { input[0], input[2], input[1] }, sorted.ToArray());
    }

    /// <summary>Two contiguous three-character runs win the two places beside the anchor.</summary>
    [TestMethod]
    public void ScatteredSubsequenceDoesNotOutrankConsecutiveMatches()
    {
        var input = new[] { Stack("abcd"), Stack("a0b1c2d"), Stack("XXabcYY"), Stack("wwBCDvv") };
        var sorted = InventorySortApi.Sort(input, Profile());
        CollectionAssert.AreEqual(new[] { input[1], input[2], input[0], input[3] }, sorted.ToArray());
    }

    /// <summary>No positive edge means first appearance is the ascending order; descending reverses only ID groups.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DisjointIdsUseFirstAppearanceAndMissingIdsRemainLast(bool descending)
    {
        var input = new[] { Stack(null), Stack("zzz"), Stack("yyy"), Stack("ZZZ"), Stack("  "), Stack("aa") };
        var sorted = InventorySortApi.Sort(input, Profile(descending));
        var expected = descending ? new[] { 5, 2, 1, 3, 0, 4 } : new[] { 1, 3, 2, 5, 0, 4 };
        CollectionAssert.AreEqual(expected.Select(i => input[i]).ToArray(), sorted.ToArray());
    }

    /// <summary>Clusters are local to preceding ties; subsequent dimensions order only equal or missing IDs.</summary>
    [TestMethod]
    public void PrefixTieGroupsHaveIndependentSimilarityRanks()
    {
        var input = new[] { Stack("red_gear", category: "B"), Stack("Blue_GEAR", 1, "A"), Stack("0", category: "B"),
            Stack("0", category: "A"), Stack("red_gear", category: "a"), Stack("BLUE_gear", 4, "a"),
            Stack("blue_gear", category: "B"), Stack(null, 2, "A"), Stack(" ", 8, "a") };
        var profile = new SortProfile(new[] { new SortRule(RuleKind.Category), new SortRule(RuleKind.IdSimilarity),
            new SortRule(RuleKind.Count, descending: true) });
        var sorted = InventorySortApi.Sort(input, profile);
        CollectionAssert.AreEqual(new[] { 5, 1, 4, 3, 8, 7, 0, 6, 2 }.Select(i => input[i]).ToArray(), sorted.ToArray());
    }

    /// <summary>The earliest ID stage owns the ID order; later ID stages cannot change its ranks.</summary>
    [TestMethod]
    [DataRow(RuleKind.IdCluster, RuleKind.IdSimilarity)]
    [DataRow(RuleKind.IdSimilarity, RuleKind.IdCluster)]
    [DataRow(RuleKind.IdSimilarity, RuleKind.IdSimilarity)]
    public void MixedAndRepeatedStagesUseOnlyFirstIdOrder(RuleKind first, RuleKind second)
    {
        var input = new[] { Stack("xpart", 2), Stack("0"), Stack("ypart"), Stack("Xpart", 9) };
        var profile = new SortProfile(new[] { new SortRule(first), new SortRule(second, descending: true),
            new SortRule(RuleKind.Count, descending: true) });
        int projections = 0;
        var sorted = InventorySortApi.Sort(Enumerable.Range(0, 4), i => { projections++; return input[i]; }, profile);
        Assert.AreEqual(4, projections);
        CollectionAssert.AreEqual(first == RuleKind.IdCluster ? new[] { 3, 0, 1, 2 } : new[] { 3, 0, 2, 1 }, sorted.ToArray());
    }

    /// <summary>Ranked IDs precede unknown IDs; comparisons outside the snapshot fall back to lexical ID order.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExternalComparersKeepLexicalFallbacks(bool descending)
    {
        var reference = new[] { Stack("zinc"), Stack("0"), Stack("pinkzinc") };
        var input = new[] { Stack(null), Stack("apple"), Stack("0"), Stack("ZINC"), Stack("berry"), Stack("PinkZinc") };
        var profile = Profile(descending);
        var captured = RuleSorter.CreateComparer(profile, reference);
        var fallback = RuleSorter.CreateComparer(profile);
        var rankedOrder = descending ? new[] { 2, 5, 3, 4, 1, 0 } : new[] { 3, 5, 2, 1, 4, 0 };
        var lexicalOrder = descending ? new[] { 3, 5, 4, 1, 2, 0 } : new[] { 2, 1, 4, 5, 3, 0 };
        CollectionAssert.AreEqual(rankedOrder.Select(i => input[i]).ToArray(), input.OrderBy(item => item, captured).ToArray());
        CollectionAssert.AreEqual(lexicalOrder.Select(i => input[i]).ToArray(), input.OrderBy(item => item, fallback).ToArray());
        Assert.AreEqual(0, captured.Compare(reference[0], input[3]));
    }

    /// <summary>On small random fixtures a brute-force substring oracle identifies the first mandatory edge.</summary>
    [TestMethod]
    public void StrongestEdgeMatchesIndependentSubstringOracle()
    {
        var random = new Random(28841);
        for (int run = 0; run < 80; run++)
        {
            var ids = Enumerable.Range(0, 10).Select(i => ((char)('k' + i)) +
                new string(Enumerable.Range(0, 14).Select(_ => (char)('a' + random.Next(4))).ToArray())).ToArray();
            var best = (from i in Enumerable.Range(0, ids.Length)
                        from j in Enumerable.Range(i + 1, ids.Length - i - 1)
                        let score = LongestSubstring(ids[i], ids[j])
                        orderby score descending, j - i, i
                        select (i, j)).First();
            var input = ids.Select(id => Stack(id)).ToArray();
            var sorted = InventorySortApi.Sort(input, Profile()).ToArray();
            Assert.AreEqual(1, Math.Abs(Array.IndexOf(sorted, input[best.i]) - Array.IndexOf(sorted, input[best.j])));
            CollectionAssert.AreEqual(sorted, InventorySortApi.Sort(sorted, Profile()).ToArray());
        }
    }

    private static int LongestSubstring(string a, string b)
    {
        int best = 0;
        for (int i = 0; i < a.Length; i++)
            for (int j = 0; j < b.Length; j++)
            {
                int length = 0;
                while (i + length < a.Length && j + length < b.Length && a[i + length] == b[j + length]) length++;
                best = Math.Max(best, length);
            }
        return best;
    }
}
