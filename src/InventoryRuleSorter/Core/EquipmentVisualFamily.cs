#nullable enable
using System;
using System.Globalization;

namespace InventoryRuleSorter;

/// <summary>Coarse, scale-independent families of equipment inventory silhouettes, within their wear slot.</summary>
internal static class EquipmentVisualFamily
{
    internal static string? GetKey(ItemInfo item)
    {
        if (string.IsNullOrWhiteSpace(item.EquipmentSlot)) return null;
        if (item.IconShape.Length != 0) return item.IconShape;
        // Some mod textures are unreadable. Their native clothing draw layer is still usable.
        return item.WearableVisualOffset is int layer ? "layer:" + layer.ToString(CultureInfo.InvariantCulture) : null;
    }

    // Sample centers in bottom-left texture coordinates. Ignore transparent padding and color.
    // Use the original aspect for stretched sampling grids (e.g. a large mod texture).
    internal static string Measure(int width, int height, Func<int, int, bool> opaque)
    {
        if (width <= 0 || height <= 0) return string.Empty;
        int cols = Math.Min(width, 32), rows = Math.Min(height, 32);
        int left = cols, right = -1, bottom = rows, top = -1, pixels = 0, ySum = 0;
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < cols; x++)
        {
            if (!opaque((int)((x + .5) * width / cols), (int)((y + .5) * height / rows))) continue;
            left = Math.Min(left, x); right = Math.Max(right, x);
            bottom = Math.Min(bottom, y); top = Math.Max(top, y);
            ySum += y; pixels++;
        }
        if (pixels == 0) return string.Empty;
        var aspect = (right - left + 1) * ((double)width / cols) / ((top - bottom + 1) * ((double)height / rows));
        var center = ((double)ySum / pixels - bottom + .5) / (top - bottom + 1);
        string outline = aspect > 1.5 ? "wide" : aspect < 1.0 / 1.5 ? "tall" : "compact";
        // The middle eighth of the height is the neutral band, symmetric about the center.
        return outline + (center > 9.0 / 16 ? ":upper" : center < 7.0 / 16 ? ":lower" : ":center");
    }
}
