using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventoryRuleSorter;

internal static class BackpackButtonLayout
{
    internal static bool BlocksToolbar(float alpha, bool interactable, bool blocksRaycasts) =>
        alpha <= 0f || !interactable || !blocksRaycasts;

    internal static Rect FindSlot(Rect weight, float toolbarRight, int screenWidth, int screenHeight,
        IReadOnlyList<Rect> occupied)
    {
        float height = Mathf.Round(weight.height * 5f / 6f);
        float width = Math.Max(24, height * 1.35f);
        float gap = Math.Max(2, Mathf.Round(weight.height * .18f));
        if (width + gap * 2 > screenWidth || height > screenHeight) return default;

        float y = Mathf.Clamp(Mathf.Round(weight.center.y - height / 2), 0, screenHeight - height);
        float right = Math.Max(gap, Mathf.Ceil(toolbarRight + weight.height * .6f));
        var button = SearchRows(right, 1);
        if (button.width > 0) return button;

        // The radial can move to the edge of the screen or up against NEI's catalog.
        // Search back from the weight indicator for an unobstructed slot on its other side.
        float left = Math.Min(screenWidth - width - gap, Mathf.Floor(weight.xMin - width - gap));
        return SearchRows(left, -1);

        Rect SearchRows(float x, int direction)
        {
            if (x < gap || x + width > screenWidth - gap) return default;
            var slot = SearchRow(x, y, direction);
            for (int offset = 1; offset <= 5 && slot.width <= 0; offset++)
            {
                float pitch = offset * (height + gap);
                slot = SearchRow(x, y - pitch, direction);
                if (slot.width <= 0) slot = SearchRow(x, y + pitch, direction);
            }
            return slot;
        }

        Rect SearchRow(float x, float row, int direction)
        {
            if (row < 0 || row + height > screenHeight) return default;
            for (; x >= gap && x + width <= screenWidth - gap; x += direction * (width + gap))
            {
                var candidate = new Rect(x, row, width, height);
                bool taken = false;
                for (int index = 0; index < occupied.Count; index++)
                {
                    var rect = occupied[index];
                    if (rect.width <= 0 || rect.height <= 0 || !candidate.Overlaps(rect)) continue;
                    taken = true;
                    break;
                }
                if (!taken) return candidate;
            }
            return default;
        }
    }
}
