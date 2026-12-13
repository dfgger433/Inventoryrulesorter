using System;
using System.IO;
using System.Linq;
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

    /// <summary>Text, arrows and icons center on the face, not the shadow or original hit area.</summary>
    [TestMethod]
    public void ContentTracksVisibleFaceWithoutMovingHitArea()
    {
        var hit = new Rect(15.5f, 20, 173, 31);
        foreach (var (phase, shift, shadow) in new[]
        {
            (ButtonPhase.Normal, 0, 2), (ButtonPhase.Hover, 1, 1),
            (ButtonPhase.Pressed, 2, 1), (ButtonPhase.Disabled, 0, 1)
        })
        {
            var artwork = ButtonVisual.Artwork(hit, phase);
            var key = ButtonVisual.Frame(phase, false, false);
            int rows = ButtonVisual.ShadowRows(key, 200, phase == ButtonPhase.Pressed ? 18 : 20, 2);
            var face = ButtonVisual.Face(artwork, (int)artwork.height, rows);
            var icon = ButtonVisual.Fit(face, 12, 7, .66f);
            var (caption, arrow) = ButtonVisual.DropDown(face);
            Assert.AreEqual(hit.yMin + shift, artwork.yMin);
            Assert.AreEqual(hit.yMax, artwork.yMax);
            Assert.AreEqual(hit.center.y + (shift - shadow) / 2f, face.center.y, .001f);
            Assert.AreEqual(face.center.x, icon.center.x, .001f);
            Assert.AreEqual(face.center.y, icon.center.y, .001f);
            Assert.AreEqual(12f / 7, icon.width / icon.height, .001f);
            Assert.AreEqual(face.center.x, caption.center.x, .001f);
            Assert.AreEqual(face.center.y, caption.center.y, .001f);
            Assert.AreEqual(face.center.y, arrow.center.y, .001f);
            Assert.IsTrue(arrow.xMin >= caption.xMax && arrow.xMax <= face.xMax);
            Assert.IsTrue(hit.yMin <= face.yMin && face.Contains(icon.min) && face.Contains(icon.max));
        }
    }

    /// <summary>Both themes share the original widget rows, with an independent 18px pressed frame.</summary>
    [TestMethod]
    public void BundledButtonCropsMatchBevelAndShadowRows()
    {
        foreach (var pack in new[] { "default", "modernity_dark" })
        {
            var editor = MaterialScreen.Editor(Path.Combine(AppContext.BaseDirectory, "resourcepacks"), pack, null);
            foreach (var (key, row) in new[] { ("button", 0), ("buttonHover", 20), ("buttonPressed", 42),
                ("buttonDisabled", 60), ("selected", 20), ("primary", 20) })
            {
                var image = editor.Sources(key).First();
                Assert.AreEqual((176, row, 200, row == 42 ? 18 : 20), (image.X, image.Y, image.Width, image.Height));
                Assert.AreEqual(row == 0 ? 2 : 1, ButtonVisual.ShadowRows(key, image.Width, image.Height, image.Border));
                Assert.AreEqual(row == 60 || (row == 0 && pack == "modernity_dark"), image.Dark);
            }
        }
        Assert.AreEqual(0, ButtonVisual.ShadowRows("button", 200, 20, 4));
        Assert.AreEqual(0, ButtonVisual.ShadowRows("button", 48, 18, 2));
    }

    /// <summary>Preserve the 2/2/2/4 outer bands and snap mirrored columns independently at 150%.</summary>
    [TestMethod]
    public void DevicePixelCutsKeepSidesMirroredAndShadowOutOfCenter()
    {
        var cuts = new (int Source, int Pixel)[8];
        int count = ButtonVisual.SliceAxis(cuts, 200, 61, 1.5f, 2, 2, true);
        CollectionAssert.AreEqual(new[] { (0, 0), (1, 2), (2, 3), (198, 58), (199, 59), (200, 61) }, cuts[..count]);
        count = ButtonVisual.SliceAxis(cuts, 20, 45, 1.5f, 2, 4, true);
        CollectionAssert.AreEqual(new[] { (0, 0), (1, 2), (2, 3), (16, 39), (17, 40), (18, 42), (19, 43), (20, 45) }, cuts[..count]);
        var artwork = new Rect(0, 0, 60, 30);
        Assert.AreEqual(14f, ButtonVisual.Face(artwork, 45, 2).center.y, .001f);
        Assert.AreEqual(15f - 1f / 3, ButtonVisual.Face(artwork, 45, 1).center.y, .001f);
        foreach (int extent in Enumerable.Range(1, 30))
        foreach (float scale in new[] { .65f, 1f, 1.25f, 1.5f, 2.75f })
        {
            count = ButtonVisual.SliceAxis(cuts, 18, extent, scale, 2, 4, true);
            Assert.AreEqual((0, 0), cuts[0]);
            Assert.AreEqual((18, extent), cuts[count - 1]);
            for (int i = 1; i < count; i++)
                Assert.IsTrue(cuts[i].Source > cuts[i - 1].Source && cuts[i].Pixel >= cuts[i - 1].Pixel);
        }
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
