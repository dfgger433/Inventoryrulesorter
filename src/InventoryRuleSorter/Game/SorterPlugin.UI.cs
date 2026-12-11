using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace InventoryRuleSorter;

internal sealed partial class SorterPlugin
{
    private BackpackButton? backpackButton;
    private RuleEditor? editor;
    private static SorterPlugin? activePlugin;
    private GameObject? inputShield;
#if INCLUDE_SORT_PREVIEW
    private SortPreviewWindow? preview;
    private readonly Dictionary<string, Sprite?> previewIcons = new(StringComparer.OrdinalIgnoreCase);
#endif

    private void SetupUi()
    {
        string root = Path.GetDirectoryName(Info.Location)!;
        editor = new RuleEditor(root, SaveProfile, message => Logger.LogWarning(message), enabled => groupOutlines!.Value = enabled);
        activePlugin = this;
        harmony!.Patch(AccessTools.Method(typeof(PlayerCamera), nameof(PlayerCamera.HandleInput)),
            prefix: new HarmonyMethod(typeof(SorterPlugin), nameof(AllowPlayerInput)));
        harmony.Patch(AccessTools.Method(typeof(PlayerCamera), "HandleDragging"),
            prefix: new HarmonyMethod(typeof(SorterPlugin), nameof(AllowInventoryPointer)));
#if INCLUDE_SORT_PREVIEW
        preview = new SortPreviewWindow(ReadSortedPreview);
#endif
        backpackButton = new BackpackButton(OpenEditor
#if INCLUDE_SORT_PREVIEW
            , OpenPreview
#endif
        );
    }

    // HandleInput polls the configured keys independently of Unity IMGUI events.
    private static bool AllowPlayerInput(PlayerCamera __instance)
    {
        if (activePlugin?.editor?.IsOpen != true || __instance != PlayerCamera.main) return true;
        if (__instance.body) __instance.body.moveDir = Vector2.zero;
        return false;
    }

    private static bool AllowInventoryPointer(PlayerCamera __instance)
    {
        var plugin = activePlugin;
        if (__instance != PlayerCamera.main || !plugin || !plugin!.isActiveAndEnabled) return true;
        if (plugin.editor?.IsOpen == true
#if INCLUDE_SORT_PREVIEW
            || plugin.preview?.IsOpen == true
#endif
        )
        {
            if (__instance.dragItem || !BackpackButton.IsBackpackOpen(__instance)) return true;
            var interact = KeyBinds.GetBind("iteminteract");
            return !Input.GetKeyDown(interact) && !Input.GetKeyUp(interact);
        }
        return plugin.backpackButton?.OwnsPointer(__instance) != true;
    }

    private void OnDisable() => editor?.Close();

    private void OnGUI()
    {
        if (!BackpackButton.IsBackpackOpen(PlayerCamera.main))
        {
            editor?.Close();
#if INCLUDE_SORT_PREVIEW
            preview?.Close();
#endif
            SetShield(false);
            return;
        }

        if (editor?.IsOpen == true) editor.OnGUI();
#if INCLUDE_SORT_PREVIEW
        else if (preview?.IsOpen == true) preview.OnGUI();
#endif
        else backpackButton?.OnGUI();

        SetShield(editor?.IsOpen == true
#if INCLUDE_SORT_PREVIEW
            || preview?.IsOpen == true
#endif
        );
    }

    private void SetShield(bool active)
    {
        if (!inputShield && active)
        {
            inputShield = new GameObject("InventoryRuleSorter Input Shield", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            inputShield.transform.SetParent(transform, false);
            var canvas = inputShield.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var hitRegion = new GameObject("Block inventory clicks", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)hitRegion.transform;
            rect.SetParent(inputShield.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            hitRegion.GetComponent<Image>().color = Color.clear;
        }
        if (inputShield && inputShield!.activeSelf != active) inputShield.SetActive(active);
    }

    private void OpenEditor()
    {
        string language = Locale.currentLangName ?? string.Empty;
        bool chinese = language.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ||
            language.Contains("中文") || language.Contains("Chinese", StringComparison.OrdinalIgnoreCase);
        string candidateDirectory = Path.Combine(Path.GetDirectoryName(Info.Location)!, "rule-candidates");
        IReadOnlyList<SortRule> candidates = Array.Empty<SortRule>();
        try
        {
            candidates = ProfileStore.ReadRuleFiles(candidateDirectory).Where(IsSupportedCandidate).ToArray();
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException)
        {
            Logger.LogWarning($"Could not load rule candidates from {candidateDirectory}. {error.Message}");
        }
        editor?.Open(InventorySortApi.CurrentProfile, candidates, GameItemCatalog.GetItems(), chinese, showGroupOutlines: ShowGroupOutlines);
    }

    private static bool IsSupportedCandidate(SortRule rule) => rule.Kind switch
    {
        RuleKind.ModName or RuleKind.Name or RuleKind.Id or RuleKind.IdCluster or RuleKind.IdSimilarity or
            RuleKind.MaterialRecipe or RuleKind.VisualSimilarity => true,
        RuleKind.Group => rule.Groups.All(group => group.Condition == null),
        _ => false
    };

#if INCLUDE_SORT_PREVIEW
    private void OpenPreview()
    {
        previewIcons.Clear();
        preview?.Open();
    }

    private IReadOnlyList<SortPreviewEntry> ReadSortedPreview(SortProfile profile) => InventorySortApi.Sort(GameItemCatalog.GetItems(), profile)
        .Select(item => new SortPreviewEntry(item, ReadIcon(item),
            $"{item.ModName}  /  {item.Category}  /  {item.EquipmentSlot}")).ToArray();

    private Sprite? ReadIcon(ItemInfo item)
    {
        if (previewIcons.TryGetValue(item.Id, out var cached)) return cached;
        Sprite? icon = null;
        try
        {
            if (!item.IsVanilla && ItemRegistry.TryGetCustomInfo(item.Id, out _) && ItemRegistry.TryGetIcon(item.Id, out var custom))
                icon = custom;
            if (!icon)
            {
                var prefab = Resources.Load<GameObject>(item.Id);
                if (prefab) icon = prefab.GetComponentInChildren<SpriteRenderer>(true)?.sprite;
            }
        }
        catch (Exception error)
        {
            Logger.LogDebug($"Could not resolve preview sprite for {item.Id}: {error.Message}");
        }
        previewIcons[item.Id] = icon;
        return icon;
    }
#endif

    private void OnDestroy()
    {
        harmony?.UnpatchSelf();
        groupOutlines = null;
        editor?.Dispose();
        if (ReferenceEquals(activePlugin, this)) activePlugin = null;
        if (inputShield) Destroy(inputShield);
#if INCLUDE_SORT_PREVIEW
        preview?.Close();
#endif
    }
}
