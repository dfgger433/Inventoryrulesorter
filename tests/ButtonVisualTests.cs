using System;
using InventoryContainerSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnityEngine;

namespace InventoryRuleSorter.Tests;

/// <summary>Shared button states and container placement in IMGUI screen coordinates.</summary>
[TestClass]
public sealed class ButtonVisualTests
{
    /// <summary>Selection and primary styling must not obscure interactive states.</summary>
    [TestMethod]
    public void InteractiveStatesOverrideSelectedAndPrimary()
    {
        Assert.AreEqual(ButtonPhase.Disabled, ButtonVisual.Resolve(false, true, true));
        Assert.AreEqual(ButtonPhase.Pressed, ButtonVisual.Resolve(true, true, true));
        Assert.AreEqual(ButtonPhase.Hover, ButtonVisual.Resolve(true, true, false));
        Assert.AreEqual(ButtonPhase.Normal, ButtonVisual.Resolve(true, false, true));
        Assert.AreEqual("buttonHover", ButtonVisual.Frame(ButtonPhase.Hover, true, false));
        Assert.AreEqual("buttonPressed", ButtonVisual.Frame(ButtonPhase.Pressed, false, true));
        Assert.AreEqual("buttonDisabled", ButtonVisual.Frame(ButtonPhase.Disabled, true, true));
        Assert.AreEqual("selected", ButtonVisual.Frame(ButtonPhase.Normal, true, false));
        Assert.AreEqual("primary", ButtonVisual.Frame(ButtonPhase.Normal, false, true));
    }

    /// <summary>Text and icons share the same face center, including fractional positions.</summary>
    [TestMethod]
    public void FaceMovesInsideTheHitAreaAndCarriesItsIcon()
    {
        var hit = new Rect(15.5f, 20, 43, 31);
        foreach (var phase in Enum.GetValues<ButtonPhase>())
        {
            var face = ButtonVisual.Face(hit, phase);
            var icon = ButtonVisual.Fit(face, 12, 7, .66f);
            Assert.AreEqual(face.center.x, icon.center.x, .001f);
            Assert.AreEqual(face.center.y, icon.center.y, .001f);
            Assert.AreEqual(12f / 7, icon.width / icon.height, .001f);
            Assert.AreEqual(hit.yMax, face.yMax);
            Assert.IsTrue(hit.yMin <= face.yMin && face.Contains(icon.min) && face.Contains(icon.max));
        }
        float hover = ButtonVisual.Face(hit, ButtonPhase.Hover).center.y;
        Assert.IsTrue(hit.center.y < hover && hover < ButtonVisual.Face(hit, ButtonPhase.Pressed).center.y);
    }

    /// <summary>Both end caps fit and remain nonempty for small, fractionally scaled surfaces.</summary>
    [TestMethod]
    public void OppositeEdgesStayInsideTheDeviceExtent()
    {
        Assert.AreEqual(5, ButtonVisual.Edge(31, 4.5f));
        for (int extent = 2; extent < 50; extent++)
        foreach (float border in new[] { .25f, 1.33f, 2.5f, 4f, 12f })
        {
            int edge = ButtonVisual.Edge(extent, border);
            Assert.IsTrue(edge > 0 && 2 * edge <= extent);
        }
    }

    /// <summary>The rightmost edge may belong to the grid, not the header.</summary>
    [TestMethod]
    public void OutsideButtonIsIndependentOfTheCapacityString()
    {
        var grid = new Rect(200, 105, 260, 435);
        foreach (int labelWidth in new[] { 20, 75, 185 })
        {
            var header = new Rect(225, 70, labelWidth, 30);
            var panel = SortButtonLayout.Include(header, grid);
            var button = SortButtonLayout.FindSlot(panel, header.center.y, header.height, 800, 600);
            Assert.AreEqual(465f, button.xMin);
            Assert.AreEqual(header.center.y, button.center.y);
            Assert.IsFalse(button.Overlaps(panel));
        }
    }

    /// <summary>Even on narrow screens a fallback must not obscure the inventory.</summary>
    [TestMethod]
    public void ContainerButtonUsesFreeScreenEdgesOrHides()
    {
        var right = new Rect(600, 10, 197, 550);
        var wide = new Rect(5, 75, 790, 515);
        var top = new Rect(5, 0, 790, 520);
        Assert.IsTrue(Place(right).xMax < right.xMin);
        Assert.IsTrue(Place(wide).yMax < wide.yMin);
        Assert.IsTrue(Place(top).yMin > top.yMax);
        Assert.AreEqual(0f, SortButtonLayout.FindSlot(new Rect(0, 0, 800, 600), 20, 30, 800, 600).width);
        Assert.AreEqual(0f, SortButtonLayout.FindSlot(right, 20, 2, 800, 600).width);

        static Rect Place(Rect panel)
        {
            var button = SortButtonLayout.FindSlot(panel, panel.yMin + 6, 30, 800, 600);
            Assert.IsTrue(button.width > 0 && !button.Overlaps(panel));
            Assert.IsTrue(button.xMin >= 0 && button.yMin >= 0 && button.xMax <= 800 && button.yMax <= 600);
            return button;
        }
    }
}
