using InventoryRuleSorter;
using UnityEngine;

namespace InventoryContainerSorter;

internal sealed class SortButton
{
    private readonly Vector3[] corners = new Vector3[4];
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
        if (SorterPlugin.Theme is not { } theme) return false;
        if (measured != camera.currentContainer || frame != Time.frameCount)
        {
            if (measured != camera.currentContainer) Hide();
            bounds = Measure(camera);
            measured = camera.currentContainer;
            frame = Time.frameCount;
        }
        if (bounds.width <= 0) { Hide(); return false; }
        bool clicked = theme.SortButton(bounds, camera.currentContainer.transform.childCount > 1);
        if (Event.current.type == EventType.Repaint && bounds.Contains(Event.current.mousePosition))
        {
            hintStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
            hintStyle.font = theme.Body.font;
            string hint = key == KeyCode.None ? theme.Text.Get("container.sort") : theme.Text.Get("container.sortKey", theme.Text.KeyName(key));
            float width = Mathf.Min(Screen.width, hintStyle.CalcSize(new GUIContent(hint)).x + 12);
            GUI.Box(new Rect(Mathf.Clamp(bounds.center.x - width / 2, 0, Screen.width - width),
                bounds.y >= 26 ? bounds.y - 26 : bounds.yMax + 4, width, 22), hint, hintStyle);
        }
        return clicked;
    }

    internal void Hide()
    {
        if (frame >= 0) SorterPlugin.Theme?.CancelPress();
        measured = pressed = null;
        bounds = default;
        frame = -2;
    }

    private Rect Measure(PlayerCamera camera)
    {
        var text = camera.containerText;
        if (!text.canvas) return default;
        var canvas = text.canvas.rootCanvas;
        var view = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null :
            canvas.worldCamera ? canvas.worldCamera : Camera.main;
        var header = ScreenRect(text.rectTransform);
        var panel = header;
        Include(camera.containerMenu.transform);
        if (camera.containerFill) Include(camera.containerFill.rectTransform);
        if (camera.containerIcon) Include(camera.containerIcon.rectTransform);
        if (camera.contPopulate) Include(camera.contPopulate.transform);
        foreach (var obj in camera.containerUnloadButtons)
            if (obj && obj.activeInHierarchy) Include(obj.transform);
        return SortButtonLayout.FindSlot(panel, header.center.y, header.height, Screen.width, Screen.height);

        void Include(Transform transform)
        {
            if (transform is not RectTransform rect) return;
            var part = ScreenRect(rect);
            // A stretched canvas root isn't the visible container bar.
            if (part.width >= Screen.width * .95f && part.height >= Screen.height * .95f) return;
            panel = SortButtonLayout.Include(panel, part);
        }

        Rect ScreenRect(RectTransform rect)
        {
            rect.GetWorldCorners(corners);
            var min = RectTransformUtility.WorldToScreenPoint(view, corners[0]);
            var max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                var point = RectTransformUtility.WorldToScreenPoint(view, corners[i]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, Screen.height - max.y, max.x, Screen.height - min.y);
        }
    }
}
