using System;
using System.IO;
using InventoryRuleSorter;
using UnityEngine;

namespace InventoryContainerSorter;

internal sealed class SortButton(string pluginDirectory, string packId, Action<string> warn) : IDisposable
{
    private Texture2D? icon;
    private GUIStyle? hintStyle;
    private Rect bounds;
    private Container? measured, pressed;
    private int frame = -2;

    // HandleDragging runs before IMGUI and can otherwise pick up the item behind the button.
    internal bool OwnsPointer(PlayerCamera camera)
    {
        if (Input.GetMouseButtonDown(0))
        {
            var mouse = Input.mousePosition;
            pressed = measured == camera.currentContainer && frame >= Time.frameCount - 1 &&
                bounds.Contains(new Vector2(mouse.x, Screen.height - mouse.y)) ? measured : null;
        }
        else if (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)) pressed = null;
        return pressed == camera.currentContainer;
    }

    internal bool Draw(PlayerCamera camera, KeyCode key)
    {
        var text = camera.containerText;
        if (!text.canvas) return false;
        var canvas = text.canvas.rootCanvas;
        var view = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null :
            canvas.worldCamera ? canvas.worldCamera : Camera.main;
        var rect = text.rectTransform;
        // Anchor to rendered glyphs rather than the often much wider text field.
        var glyphs = text.textBounds;
        if (glyphs.size.x <= 0) return false;
        var top = RectTransformUtility.WorldToScreenPoint(view, rect.TransformPoint(glyphs.max));
        var bottom = RectTransformUtility.WorldToScreenPoint(view, rect.TransformPoint(glyphs.min));
        float height = top.y - bottom.y;
        if (height < 5f) return false;
        float side = Mathf.Round(Mathf.Clamp(height * 1.65f, 22, 48));
        float left = Mathf.Round(top.x + side * 0.2f);
        if (left + side > Screen.width || left < 0) return false;
        bounds = new Rect(left, Mathf.Round(Screen.height - (top.y + bottom.y + side) / 2), side, side);
        measured = camera.currentContainer;
        frame = Time.frameCount;
        icon ??= LoadIcon();
        bool clicked = GUI.Button(bounds, GUIContent.none);
        float pad = Mathf.Round(side / 9);
        GUI.DrawTexture(new Rect(bounds.x + pad, bounds.y + pad, side - 2 * pad, side - 2 * pad), icon);
        if (Event.current.type == EventType.Repaint && bounds.Contains(Event.current.mousePosition))
        {
            hintStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
            string hint = key == KeyCode.None ? "Sort" : $"Sort [{key}]";
            float width = hintStyle.CalcSize(new GUIContent(hint)).x + 12;
            GUI.Box(new Rect(Mathf.Clamp(bounds.center.x - width / 2, 0, Screen.width - width),
                bounds.y >= 26 ? bounds.y - 26 : bounds.yMax + 4, width, 22), hint, hintStyle);
        }
        return clicked;
    }

    private Texture2D LoadIcon()
    {
        var screen = MaterialScreen.Container(Path.Combine(pluginDirectory, "resourcepacks"), packId, warn);
        var icon = EditorTheme.LoadIcon(screen, warn);
        if (icon != null) return icon;

        using var stream = typeof(SortButton).Assembly.GetManifestResourceStream("InventoryContainerSorter.Sort.png");
        using var bytes = new MemoryStream();
        stream!.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        texture.LoadImage(bytes.ToArray(), true);
        return texture;
    }

    public void Dispose()
    {
        if (icon) UnityEngine.Object.Destroy(icon);
        icon = null;
    }
}
