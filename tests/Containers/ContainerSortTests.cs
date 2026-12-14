using System;
using System.Linq;
using InventoryContainerSorter;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnityEngine;

namespace InventoryRuleSorter.Tests;

[TestClass]
public sealed class ContainerSortTests
{
    private static readonly SortProfile ById = new(new[] { new SortRule(RuleKind.Id) });
    private static ItemInfo Describe(int id) => new(id == 4 ? "apple" : "tea", null, null, true, null, null);

    [TestMethod]
    public void ReversesTheApiResultIncludingTiesWithoutChangingSource()
    {
        int[] input = { 31, 4, 19 };
        var normal = ContainerOrder.Create(input, Describe, id => id, false, ById);
        var reverse = ContainerOrder.Create(input, Describe, id => id, true, ById);

        CollectionAssert.AreEqual(new[] { 1, 0, 2 }, normal.Permutation(input));
        CollectionAssert.AreEqual(new[] { 2, 0, 1 }, reverse.Permutation(input));
        CollectionAssert.AreEqual(new[] { 31, 4, 19 }, input);
    }

    [TestMethod]
    public void RefreshOnlyUsesLiveInstancesAndAppendsNewItemsInNativeOrder()
    {
        var order = ContainerOrder.Create(new[] { 31, 4, 19 }, Describe, id => id, false, ById);
        int[] live = { 77, 19, 28, 4 };
        int[] displayed = order.Permutation(live).Select(i => live[i]).ToArray();

        CollectionAssert.AreEqual(new[] { 4, 19, 77, 28 }, displayed);
        CollectionAssert.AreEquivalent(live, displayed);
        Assert.AreEqual(0, order.Permutation(Array.Empty<int>()).Length);
        CollectionAssert.AreEqual(new[] { 0 }, order.Permutation(new[] { 19 }));
    }

    [TestMethod]
    public void DuplicateInstanceIsRejectedBeforeApplyingOrder()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ContainerOrder.Create(new[] { 1, 1 }, Describe, id => id, true, ById));
    }

    [TestMethod]
    public void KeyCaptureIsOptInAndEscapeUnbindsOnlyWhileListening()
    {
        var draft = new ContainerDraft(false, KeyCode.None);
        Assert.IsFalse(draft.Reverse);
        Assert.AreEqual(KeyCode.None, draft.Key);
        Assert.IsFalse(draft.Capture(KeyCode.G));
        draft.Listening = true;
        Assert.IsFalse(draft.Capture(KeyCode.None));
        Assert.IsTrue(draft.Capture(KeyCode.G));
        Assert.IsFalse(draft.Capture(KeyCode.Escape));
        Assert.AreEqual(KeyCode.G, draft.Key);
        draft.Listening = true;
        Assert.IsTrue(draft.Capture(KeyCode.Escape));
        Assert.AreEqual(KeyCode.None, draft.Key);
        Assert.IsFalse(draft.Listening);
    }
}
