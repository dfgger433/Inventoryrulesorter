using System;
using UnityEngine;

namespace InventoryContainerSorter;

internal static class SortButtonLayout
{
    internal static Rect Include(Rect bounds, Rect part)
    {
        if (part.width <= 0 || part.height <= 0) return bounds;
        if (bounds.width <= 0 || bounds.height <= 0) return part;
        return Rect.MinMaxRect(Math.Min(bounds.xMin, part.xMin), Math.Min(bounds.yMin, part.yMin),
            Math.Max(bounds.xMax, part.xMax), Math.Max(bounds.yMax, part.yMax));
    }

    internal static Rect FindSlot(Rect panel, float centerY, float size, int width, int height)
    {
        if (panel.width <= 0 || panel.height <= 0 || panel.xMax <= 0 || panel.yMax <= 0 ||
            panel.xMin >= width || panel.yMin >= height || size < 8) return default;
        float side = Math.Clamp(Mathf.Round(size), 22, 48);
        float gap = Math.Max(3, Mathf.Round(side * .18f));
        if (side + 2 * gap > Math.Min(width, height)) return default;
        float y = Math.Clamp(Mathf.Round(centerY - side / 2), gap, height - gap - side);
        float right = Mathf.Ceil(panel.xMax + gap);
        if (right + side <= width - gap) return new Rect(right, y, side, side);
        float left = Mathf.Floor(panel.xMin - gap - side);
        if (left >= gap) return new Rect(left, y, side, side);
        float x = Math.Clamp(Mathf.Floor(panel.xMax - side), gap, width - gap - side);
        float above = Mathf.Floor(panel.yMin - gap - side);
        if (above >= gap) return new Rect(x, above, side, side);
        float below = Mathf.Ceil(panel.yMax + gap);
        return below + side <= height - gap ? new Rect(x, below, side, side) : default;
    }
}
