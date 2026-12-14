using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;
using UnityEngine.UI;

namespace InventoryRuleSorter;

internal sealed class BackpackButton
{
    internal const string NeiGuid = "casualtiesunknown.notenoughitems";

    private readonly EditorTheme _theme;
    private readonly Action _openEditor;
#if INCLUDE_SORT_PREVIEW
    private readonly Action _openPreview;
#endif
    private readonly Vector3[] _corners = new Vector3[4];
    private readonly List<CanvasGroup> _groups = new();
    private readonly List<Selectable> _selectables = new List<Selectable>();
    private readonly List<InvButton> _inventorySlots = new List<InvButton>();
    private readonly List<Rect> _occupied = new List<Rect>();
    private readonly NeiFootprint _nei = new NeiFootprint();
    private GUIStyle? _hintStyle;
    private PlayerCamera? _measuredCamera;
    private int _measuredFrame = -1;
    private PlayerCamera? _pressCamera;
    private Rect _button;
    private bool _visible;

    internal BackpackButton(EditorTheme theme, Action openEditor
#if INCLUDE_SORT_PREVIEW
        , Action openPreview
#endif
    )
    {
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _openEditor = openEditor ?? throw new ArgumentNullException(nameof(openEditor));
#if INCLUDE_SORT_PREVIEW
        _openPreview = openPreview ?? throw new ArgumentNullException(nameof(openPreview));
#endif
    }

    internal bool OwnsPointer(PlayerCamera camera)
    {
        if (!CanShow(camera))
        {
            _pressCamera = null;
            _measuredFrame = -1;
            return false;
        }

        // PlayerCamera handles drag and world pickup in Update, before IMGUI sees the click.
        if (Input.GetMouseButtonDown(0))
        {
            var mouse = Input.mousePosition;
            var pointer = new Vector2(mouse.x, Screen.height - mouse.y);
            _pressCamera = _measuredCamera == camera && _measuredFrame >= Time.frameCount - 1 &&
                _button.Contains(pointer) ? camera : null;
        }
        else if (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
        {
            _pressCamera = null;
        }
        return _pressCamera == camera;
    }

    internal void OnGUI()
    {
        var camera = PlayerCamera.main;
        if (!CanShow(camera) || !TryPosition(camera, out var button)) { Hide(); return; }
        _visible = true;
        var input = Event.current;
        bool hovered = button.Contains(input.mousePosition);
#if INCLUDE_SORT_PREVIEW
        bool previewRequested = input.shift;
#endif
        if (_theme.SettingsButton(button))
        {
            _visible = false;
#if INCLUDE_SORT_PREVIEW
            if (previewRequested) _openPreview();
            else
#endif
                _openEditor();
        }
        if (hovered && input.type == EventType.Repaint) DrawHint(button);
    }

    internal void Hide()
    {
        if (_visible) _theme.CancelPress();
        _visible = false;
        _pressCamera = null;
        _measuredFrame = -1;
    }

    private void DrawHint(Rect button)
    {
#if INCLUDE_SORT_PREVIEW
        string hint = _theme.Text.Get("backpack.debugHint");
#else
        string hint = _theme.Text.Get("backpack.hint");
#endif
        _hintStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        _hintStyle.font = _theme.Body.font;
        float width = Mathf.Min(Screen.width - 8, _hintStyle.CalcSize(new GUIContent(hint)).x + 8);
        float x = Mathf.Clamp(button.center.x - width / 2, 4, Screen.width - width - 4);
        float y = button.yMin >= 26 ? button.yMin - 26 : button.yMax + 4;
        int depth = GUI.depth;
        GUI.depth = -10;
        try { GUI.Box(new Rect(x, y, width, 22), hint, _hintStyle); }
        finally { GUI.depth = depth; }
    }

    internal static bool IsBackpackOpen(PlayerCamera? camera) =>
        camera && camera!.isActiveAndEnabled && camera.body && camera.body.alive && camera.body.conscious &&
        camera.radialOpen && camera.radialMenu && camera.radialMenu.gameObject.activeInHierarchy &&
        WorldGeneration.world && !WorldGeneration.world.cutsceneActive && !PauseHandler.paused &&
        !SettingsMenu.instance && !ScrollableText.textExists && !(ConsoleScript.instance && ConsoleScript.instance.active) &&
        !(MinigameBase.main && MinigameBase.main.currentMinigame) && !(LiquidTransfer.instance && LiquidTransfer.instance.isActiveAndEnabled) &&
        !camera.currentContainer && !Active(camera.containerMenu) && !Active(camera.tradeMenu) && !Active(camera.craftingPanel) &&
        !Active(camera.woundView) && !Active(camera.itemCustomizer);

    private static bool Active(GameObject? obj) => obj && obj!.activeInHierarchy;

    private bool CanShow(PlayerCamera camera)
    {
        if (!IsBackpackOpen(camera) || camera.dragItem || !camera.mainCanvas || !camera.mainCanvas.isActiveAndEnabled)
            return false;

        // UIT keeps radialOpen true and masks the native menu with a CanvasGroup. IMGUI
        // doesn't inherit that mask. Recheck it even when this frame's layout is cached.
        camera.radialMenu.GetComponentsInParent(false, _groups);
        foreach (var group in _groups)
        {
            if (!group || !group.enabled) continue;
            if (BackpackButtonLayout.BlocksToolbar(group.alpha, group.interactable, group.blocksRaycasts)) return false;
            if (group.ignoreParentGroups) break;
        }
        return !_nei.ModalOpen;
    }

    private bool TryPosition(PlayerCamera camera, out Rect button)
    {
        if (Time.frameCount == _measuredFrame && _measuredCamera == camera)
        {
            button = _button;
            return button.width > 0;
        }

        _measuredFrame = Time.frameCount;
        _measuredCamera = camera;
        button = _button = default;
        var weight = camera.radialMenu.Find("WeightImage") as RectTransform;
        if (!weight || !weight!.gameObject.activeInHierarchy)
            weight = camera.weightText ? camera.weightText.rectTransform : null;
        if (!weight || !weight!.gameObject.activeInHierarchy) return false;
        var canvas = camera.mainCanvas.rootCanvas;
        var renderCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null :
            canvas.worldCamera ? canvas.worldCamera : Camera.main;
        var anchor = ScreenRect(weight, renderCamera);
        if (anchor.height < 8) return false; // The radial is still opening.

        float right = anchor.xMax;
        // Reserve the stock customizer's position even when its action is currently hidden.
        if (camera.customizeOpenObject && camera.customizeOpenObject.transform is RectTransform customize &&
            customize.IsChildOf(camera.radialMenu))
            right = Mathf.Max(right, ScreenRect(customize, renderCamera).center.x + anchor.height / 2);

        _occupied.Clear();
        _nei.AddOccupiedRects(_occupied);
        _selectables.Clear();
        camera.mainCanvas.GetComponentsInChildren(false, _selectables);
        foreach (var control in _selectables)
        {
            if (control && control.isActiveAndEnabled && control.transform is RectTransform rect &&
                control.targetGraphic && control.targetGraphic.raycastTarget)
                _occupied.Add(ScreenRect(rect, renderCamera));
        }
        _selectables.Clear();
        camera.radialMenu.GetComponentsInChildren(false, _inventorySlots);
        foreach (var slot in _inventorySlots)
        {
            if (slot && slot.isActiveAndEnabled && slot.transform is RectTransform rect)
                _occupied.Add(ScreenRect(rect, renderCamera));
        }
        _inventorySlots.Clear();

        button = _button = BackpackButtonLayout.FindSlot(anchor, right, Screen.width, Screen.height, _occupied);
        return button.width > 0;
    }

    private Rect ScreenRect(RectTransform rect, Camera? renderCamera)
    {
        rect.GetWorldCorners(_corners);
        var min = RectTransformUtility.WorldToScreenPoint(renderCamera, _corners[0]);
        var max = min;
        for (int i = 1; i < _corners.Length; i++)
        {
            var point = RectTransformUtility.WorldToScreenPoint(renderCamera, _corners[i]);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        return Rect.MinMaxRect(min.x, Screen.height - max.y, max.x, Screen.height - min.y);
    }

    private sealed class NeiFootprint
    {
        private BaseUnityPlugin? _plugin;
        private PropertyInfo? _active, _modalOpen, _showLeft, _showRight;
        private FieldInfo? _window, _scale, _left, _right, _catalogControls, _close;

        private bool TryBind()
        {
            if (!Chainloader.PluginInfos.TryGetValue(NeiGuid, out var info) || !info.Instance || !info.Instance.isActiveAndEnabled)
                return false;
            if (_plugin != info.Instance) Bind(info.Instance);
            return true;
        }

        // Sidebars share the backpack; only a foreground window replaces it.
        internal bool ModalOpen
        {
            get
            {
                if (!TryBind() || _modalOpen == null) return false;
                try
                {
                    return _window?.GetValue(_plugin) is { } view && _modalOpen.GetValue(view) is true &&
                        _active?.GetValue(_plugin) is not false;
                }
                catch (TargetInvocationException) { return false; }
            }
        }

        internal void AddOccupiedRects(List<Rect> occupied)
        {
            if (!TryBind()) return;
            try
            {
                if (_active?.GetValue(_plugin) is false) return;
                var view = _window?.GetValue(_plugin);
                if (view != null && _scale?.GetValue(view) is float scale && scale > 0 &&
                    _right?.GetValue(view) is Rect panel && _catalogControls?.GetValue(view) is Rect footer &&
                    _close?.GetValue(view) is Rect close)
                {
                    if (_showRight?.GetValue(view) is not false)
                    {
                        occupied.Add(Scale(panel, scale));
                        occupied.Add(Scale(footer, scale));
                    }
                    if (_showLeft?.GetValue(view) is not false && _left?.GetValue(view) is Rect bookmarks)
                        occupied.Add(Scale(bookmarks, scale));
                    occupied.Add(Scale(close, scale));
                    return;
                }
            }
            catch (TargetInvocationException) { /* The overlay may still be initializing. */ }

            // Compatible fallback from NEI's reference viewport at default settings.
            float x = Screen.width / 2560f, y = Screen.height / 1440f;
            occupied.Add(new Rect(1831 * x, 135 * y, 719 * x, (1362 - 135) * y));
            occupied.Add(new Rect(Screen.width - 60 * y, 8 * y, 44 * y, 44 * y));
        }

        private void Bind(BaseUnityPlugin plugin)
        {
            _plugin = plugin;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var type = plugin.GetType();
            _active = type.GetProperty("OverlayActive", flags);
            _window = type.GetField("_window", flags);
            var view = _window?.FieldType;
            _modalOpen = view?.GetProperty("ModalOpen", flags);
            _showLeft = view?.GetProperty("ShowLeft", flags);
            _showRight = view?.GetProperty("ShowRight", flags);
            _scale = view?.GetField("_scale", flags);
            _left = view?.GetField("_left", flags);
            _right = view?.GetField("_right", flags);
            _catalogControls = view?.GetField("_catalogControls", flags);
            _close = view?.GetField("_closeOverlayButton", flags);
        }

        private static Rect Scale(Rect rect, float scale) => new Rect(rect.position * scale, rect.size * scale);
    }
}
