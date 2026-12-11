using System.Collections.Generic;
using UnityEngine;

namespace InventoryRuleSorter;

internal static class GroupOutlineRenderer
{
    internal static GroupEdges Edges(IReadOnlyList<string> keys, int index, int columns) =>
        OutlinePage.Edges(keys, index, columns);

    internal static Color ColorFor(string key) => Tint(OutlinePage.Hash(0, key), false);
    private static Color Tint(uint hash, bool inner) => Color.HSVToRGB((hash % 3600) / 3600f, inner ? .38f : .72f, 1f);

    // Both views pass the full cell pitch including the gutter so joined segments meet.
    internal static void Draw(OutlinePage page, int columns, Rect firstCell)
    {
        if (page.Strokes.Count == 0) return;
        var texture = Texture2D.whiteTexture;
        Color previous = GUI.color;
        try
        {
            foreach (var stroke in page.Strokes)
            {
                float line = stroke.Depth == 0 ? 2f : 1f;
                const float inset = 2f;
                var edges = stroke.Insets;
                float x = firstCell.x + (stroke.Cell % columns) * firstCell.width;
                float y = firstCell.y + (stroke.Cell / columns) * firstCell.height;
                float right = x + firstCell.width, bottom = y + firstCell.height;
                if ((edges & GroupEdges.Left) != 0) x += inset;
                if ((edges & GroupEdges.Right) != 0) right -= inset;
                if ((edges & GroupEdges.Top) != 0) y += inset;
                if ((edges & GroupEdges.Bottom) != 0) bottom -= inset;
                GUI.color = Tint(stroke.Color, stroke.Depth > 0);
                var rect = stroke.Edge switch
                {
                    GroupEdges.Left => new Rect(x, y, line, bottom - y),
                    GroupEdges.Right => new Rect(right - line, y, line, bottom - y),
                    GroupEdges.Top => new Rect(x, y, right - x, line),
                    _ => new Rect(x, bottom - line, right - x, line)
                };
                GUI.DrawTexture(rect, texture);
            }
        }
        finally { GUI.color = previous; }
    }
}
