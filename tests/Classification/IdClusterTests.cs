using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Exercises the input-dependent ID cluster stage through the public sorting APIs.</summary>
[TestClass]
public sealed class IdClusterTests
{
    /// <summary>Only the order of known clusters reverses; ties keep their source order.</summary>
    /// <param name="descending">Whether to reverse cluster order.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClusterOrderUsesFirstAppearanceNotIdOrStackSize(bool descending)
    {
        var missing = Stack(null, 20);
        var space = Stack("  ", 2);
        var z1 = Stack("zinc", 8);
        var a = Stack("apple", 100);
        var z2 = Stack("ZINC", 3);
        var m = Stack("moss", 1);
        var input = new[] { missing, z1, a, z2, space, m };
        var original = input.ToArray();
        var profile = new SortProfile(new[] { new SortRule(RuleKind.IdCluster, descending) });

        var sorted = InventorySortApi.Sort(input, profile);

        var expected = descending ? new[] { m, a, z1, z2, missing, space }
                                  : new[] { z1, z2, a, m, missing, space };
        CollectionAssert.AreEqual(expected, sorted.ToArray());
        CollectionAssert.AreEqual(original, input);
    }

    /// <summary>Each prefix tie has its own encounter order; Count sorts only within one cluster.</summary>
    [TestMethod]
    public void ClusterRanksAreLocalToAllPrecedingRules()
    {
        var hatA = Stack("apple", 1, "gear", "hat");
        var hatZ = Stack("zinc", 1, "gear", "hat");
        var armZ = Stack("zinc", 7, "gear", "arms");
        var armA = Stack("apple", 20, "gear", "arms");
        var armZ2 = Stack("ZINC", 3, "GEAR", "ARMS");
        var otherA = Stack("apple", 1, "tools", "arms");
        var otherZ = Stack("zinc", 1, "tools", "arms");
        var missing = Stack(null, 2, "gear", "arms");
        var space = Stack(" ", 6, "gear", "arms");
        var input = new[] { hatA, otherA, armZ2, missing, armA, hatZ, otherZ, armZ, space };
        var profile = new SortProfile(new[] {
            new SortRule(RuleKind.Category), new SortRule(RuleKind.EquipmentSlot),
            new SortRule(RuleKind.IdCluster), new SortRule(RuleKind.Count, descending: true),
        });

        var sorted = InventorySortApi.Sort(input, profile);

        CollectionAssert.AreEqual(new[] { armZ, armZ2, armA, space, missing, hatA, hatZ, otherA, otherZ }, sorted.ToArray());
    }

    /// <summary>A second cluster stage cannot override the first or trigger a second projection.</summary>
    [TestMethod]
    public void GenericSortReturnsOriginalStacksAndProjectsEachExactlyOnce()
    {
        var input = new[] { "zinc-small", "apple", "zinc-large", "zinc-twin" };
        var sourceOrder = input.ToArray();
        var metadata = new[] { Stack("zinc", 1), Stack("apple", 100), Stack("ZINC", 4), Stack("zinc", 4) };
        var metadataByStack = input.Zip(metadata).ToDictionary(pair => pair.First, pair => pair.Second);
        var calls = input.ToDictionary(stack => stack, _ => 0);
        var profile = new SortProfile(new[] {
            new SortRule(RuleKind.IdCluster), new SortRule(RuleKind.Count, descending: true),
            new SortRule(RuleKind.IdCluster, descending: true),
        });

        var sorted = InventorySortApi.Sort(input, stack => {
            calls[stack]++;
            return metadataByStack[stack];
        }, profile);

        CollectionAssert.AreEqual(new[] { "zinc-large", "zinc-twin", "zinc-small", "apple" }, sorted.ToArray());
        CollectionAssert.AreEqual(sourceOrder, input);
        Assert.IsTrue(calls.Values.All(count => count == 1), "Projection must run exactly once for every stack.");
    }

    /// <summary>A captured rank is keyed by prefix and ID, not object identity; unranked IDs follow.</summary>
    /// <param name="descending">Whether to reverse known and unranked ID order.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ComparerWithInputOrderRanksNewInstancesAndUnseenIds(bool descending)
    {
        var profile = new SortProfile(new[] { new SortRule(RuleKind.Category), new SortRule(RuleKind.IdCluster, descending) });
        var reference = new[] { Stack("zinc"), Stack("apple"), Stack("oak", category: "other") };
        var comparer = RuleSorter.CreateComparer(profile, reference);
        var zinc = Stack("ZINC");
        var apple = Stack("APPLE");
        var birch = Stack("birch");
        var oak = Stack("oak"); // Known only under another prefix.
        var missing = Stack(null);
        var input = new[] { oak, missing, apple, birch, zinc };

        var sorted = input.OrderBy(item => item, comparer).ToArray();

        var expected = descending ? new[] { apple, zinc, oak, birch, missing }
                                  : new[] { zinc, apple, birch, oak, missing };
        CollectionAssert.AreEqual(expected, sorted);
        Assert.AreEqual(0, comparer.Compare(zinc, reference[0]));
    }

    /// <summary>Without a reference order the comparer uses case-insensitive lexical ID order.</summary>
    /// <param name="descending">Whether to reverse nonmissing IDs.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ComparerWithoutInputOrderFallsBackToId(bool descending)
    {
        var profile = new SortProfile(new[] { new SortRule(RuleKind.IdCluster, descending) });
        var comparer = RuleSorter.CreateComparer(profile);
        var zinc = Stack("ZINC");
        var apple = Stack("apple");
        var missing = Stack(null);
        var input = new[] { missing, zinc, apple };

        var sorted = input.OrderBy(item => item, comparer).ToArray();

        CollectionAssert.AreEqual(descending ? new[] { zinc, apple, missing } : new[] { apple, zinc, missing }, sorted);
        Assert.AreEqual(0, comparer.Compare(zinc, Stack("zinc")));
    }

    private static ItemInfo Stack(string? id, int count = 1, string? category = null, string? slot = null) =>
        new(id, name: null, modName: null, isVanilla: true, category, slot, count: count);
}
