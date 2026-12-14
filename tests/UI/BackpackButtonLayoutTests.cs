using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnityEngine;

namespace InventoryRuleSorter.Tests;

[TestClass]
public sealed class BackpackButtonLayoutTests
{
    /// <summary>UIT masks the active radial on open, then restores its original group on close.</summary>
    [TestMethod]
    public void TerminalMaskHidesTheToolbarUntilTheBackpackIsRestored()
    {
        Assert.IsFalse(BackpackButtonLayout.BlocksToolbar(1f, true, true));
        Assert.IsTrue(BackpackButtonLayout.BlocksToolbar(0f, false, false));
        Assert.IsFalse(BackpackButtonLayout.BlocksToolbar(1f, true, true));
    }

    /// <summary>A visible but disabled backpack must not intercept clicks either.</summary>
    [TestMethod]
    public void OtherMenusCanBlockTheToolbarWithoutChangingRadialOpen()
    {
        Assert.IsTrue(BackpackButtonLayout.BlocksToolbar(0f, true, true));
        Assert.IsTrue(BackpackButtonLayout.BlocksToolbar(1f, false, true));
        Assert.IsTrue(BackpackButtonLayout.BlocksToolbar(1f, true, false));
        Assert.IsFalse(BackpackButtonLayout.BlocksToolbar(.5f, true, true));
    }

    [TestMethod]
    public void UsesTheRightToolbarWhenThereIsRoom()
    {
        var weight = new Rect(300, 200, 60, 36);
        var button = BackpackButtonLayout.FindSlot(weight, 380, 800, 600, Array.Empty<Rect>());

        Assert.AreEqual(402f, button.xMin);
        Assert.AreEqual(weight.center.y, button.center.y);
    }

    [TestMethod]
    public void StaysVisibleWhenTheBackpackMovesToTheRightEdge()
    {
        var weight = new Rect(710, 200, 60, 36);
        var button = BackpackButtonLayout.FindSlot(weight, 790, 800, 600, Array.Empty<Rect>());

        Assert.IsTrue(button.width > 0 && button.xMax <= weight.xMin);
        Assert.AreEqual(weight.center.y, button.center.y);
    }

    [TestMethod]
    public void FindsSpaceBetweenTheCatalogAndBookmarksWithoutCoveringNativeControls()
    {
        var weight = new Rect(440, 200, 60, 36);
        var catalog = new Rect(500, 0, 300, 600);
        var bookmarks = new Rect(0, 0, 360, 600);
        var control = new Rect(380, 200, 60, 36);
        var button = BackpackButtonLayout.FindSlot(weight, weight.xMax, 800, 600,
            new[] { catalog, bookmarks, control });

        Assert.IsTrue(button.width > 0);
        Assert.IsTrue(button.xMin >= bookmarks.xMax && button.xMax <= weight.xMin);
        Assert.IsFalse(button.Overlaps(control));
    }
}
