using System;
using UnityEngine;

namespace InventoryRuleSorter;

internal enum ButtonPhase { Normal, Hover, Pressed, Disabled }

internal static class ButtonVisual
{
    internal static ButtonPhase Resolve(bool enabled, bool inside, bool captured) =>
        !enabled ? ButtonPhase.Disabled : !inside ? ButtonPhase.Normal : captured ? ButtonPhase.Pressed : ButtonPhase.Hover;

    internal static string Frame(ButtonPhase phase, bool selected, bool primary) => phase switch
    {
        ButtonPhase.Disabled => "buttonDisabled",
        ButtonPhase.Pressed => "buttonPressed",
        ButtonPhase.Hover => "buttonHover",
        _ => primary ? "primary" : selected ? "selected" : "button"
    };

    // Only the face sinks. Neither the hit area nor the bottom edge moves.
    internal static Rect Face(Rect hit, ButtonPhase phase)
    {
        float shift = phase == ButtonPhase.Pressed ? 2 : phase == ButtonPhase.Hover ? 1 : 0;
        return Rect.MinMaxRect(hit.xMin, hit.yMin + shift, hit.xMax, hit.yMax);
    }

    internal static Rect Fit(Rect face, int width, int height, float fraction)
    {
        float scale = fraction * Math.Min(face.width / width, face.height / height);
        float w = width * scale, h = height * scale;
        return new Rect(face.center.x - w / 2, face.center.y - h / 2, w, h);
    }

    // Quantize opposite edges from the outside in so both borders survive fractional GUI scales.
    internal static int Edge(int extent, float scaledBorder) =>
        Math.Min(extent / 2, Math.Max(1, (int)Math.Floor(scaledBorder + .5f)));
}
