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

    // Only the artwork sinks. Neither the hit area nor the bottom edge moves.
    internal static Rect Artwork(Rect hit, ButtonPhase phase)
    {
        float shift = phase == ButtonPhase.Pressed ? 2 : phase == ButtonPhase.Hover ? 1 : 0;
        return Rect.MinMaxRect(hit.xMin, hit.yMin + shift, hit.xMax, hit.yMax);
    }

    // Preserve custom frames' declared, symmetric borders outside this widget format.
    internal static int ShadowRows(string key, int width, int height, int border) =>
        width != 200 || height is not (18 or 20) || border != 2 ? 0 : key switch
        {
            "button" => 2,
            "buttonHover" or "buttonPressed" or "buttonDisabled" or "selected" or "primary" => 1,
            _ => 0
        };

    // The two outer outlines balance each other. Exclude only the shadow just above
    // the bottom outline, using the same snapped boundaries that paint those rows.
    internal static Rect Face(Rect artwork, int deviceHeight, int shadowRows)
    {
        float scale = deviceHeight / artwork.height;
        int shadow = Pixels(1 + shadowRows, scale) - Pixels(1, scale);
        artwork.height -= Math.Min(deviceHeight - 1, shadow) / scale;
        return artwork;
    }

    internal static (Rect Label, Rect Arrow) DropDown(Rect face)
    {
        float inset = Math.Min(28, face.width / 4);
        var arrow = new Rect(face.xMax - inset + 2, face.y, Math.Max(0, inset - 8), face.height);
        face.xMin += inset;
        face.xMax -= inset;
        return (face, arrow);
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

    private static int Pixels(int texels, float scale) => Math.Max(texels, (int)Math.Floor(texels * scale + .5f));

    // At fractional scales a single point-sampled quad can skip a highlight or round
    // opposite edges differently. Split only uneven bands, measuring from each end.
    internal static int SliceAxis(Span<(int Source, int Pixel)> cuts, int source, int pixels, float scale,
        int border, int endBorder, bool pixelEdges)
    {
        int start = Edge(pixels, border * Math.Max(1, scale));
        int end = border == endBorder ? start : Math.Min(pixels - start, Pixels(endBorder, scale));
        int count = 0;
        cuts[count++] = (0, 0);
        if (pixelEdges && start == Pixels(border, scale) && start % border != 0)
            for (int i = 1; i < border; i++) cuts[count++] = (i, Pixels(i, scale));
        cuts[count++] = (border, start);
        cuts[count++] = (source - endBorder, pixels - end);
        if (pixelEdges && end == Pixels(endBorder, scale) && end % endBorder != 0)
            for (int i = endBorder - 1; i > 0; i--) cuts[count++] = (source - i, pixels - Pixels(i, scale));
        cuts[count++] = (source, pixels);
        return count;
    }
}
