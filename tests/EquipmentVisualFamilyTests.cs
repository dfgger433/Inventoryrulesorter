using System;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

[TestClass]
public class EquipmentVisualFamilyTests
{
    [TestMethod]
    public void SilhouetteIgnoresTransparentPaddingAndUniformScale()
    {
        // A broad upper body with a narrow lower stem; offset and scale it in the sprite rect.
        static string Shape(int scale, int pad) => EquipmentVisualFamily.Measure(8 * scale + 2 * pad, 8 * scale + 2 * pad,
            (x, y) => x >= pad && x < pad + 8 * scale && y >= pad && y < pad + 8 * scale &&
                ((y - pad) / scale >= 4 || (x - pad) / scale == 3));
        Assert.AreEqual("compact:upper", Shape(1, 0));
        Assert.AreEqual(Shape(1, 0), Shape(2, 3));
        Assert.AreEqual(Shape(1, 0), Shape(8, 0));
        Assert.AreEqual("wide:center", EquipmentVisualFamily.Measure(30, 3, (_, _) => true));
        Assert.AreEqual("tall:center", EquipmentVisualFamily.Measure(3, 30, (_, _) => true));
    }

    [TestMethod]
    public void CapsPixelReadsAndTreatsAnEmptySilhouetteAsMissing()
    {
        int reads = 0;
        string empty = EquipmentVisualFamily.Measure(8192, 1024, (x, y) =>
        {
            Assert.IsTrue(x >= 0 && x < 8192 && y >= 0 && y < 1024);
            reads++; return false;
        });
        Assert.AreEqual(32 * 32, reads);
        Assert.AreEqual(string.Empty, empty);
        Assert.AreEqual(string.Empty, EquipmentVisualFamily.Measure(0, 0, (_, _) => throw new InvalidOperationException()));
    }

    [TestMethod]
    public void MissingSilhouetteUsesTheWearLayerOnlyWithinEquipment()
    {
        var equip = new ItemInfo("unrelated-id", "unrelated-name", null, false, null, "ankle");
        var layer = equip.WithWearableVisualOffset(-5);
        Assert.IsNull(EquipmentVisualFamily.GetKey(equip));
        Assert.AreEqual("layer:-5", EquipmentVisualFamily.GetKey(layer));
        var shaped = layer.WithIcon("unrelated-sprite", 1, "compact:upper").WithRuntimeState();
        Assert.AreEqual("compact:upper", EquipmentVisualFamily.GetKey(shaped));
        Assert.AreEqual(-5, shaped.WearableVisualOffset);
        Assert.IsNull(EquipmentVisualFamily.GetKey(new ItemInfo(null, null, null, false, null, null)
            .WithIcon("any", 1, "compact:upper").WithWearableVisualOffset(-5)));
    }
}
