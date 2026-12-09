using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CUCoreLib.Registries;
using UnityEngine;
using UnityEngine.UI;

namespace InventoryRuleSorter;

internal sealed partial class SorterPlugin
{
    private BackpackButton? backpackButton;
    private RuleEditor? editor;
    private GameObject? inputShield;
#if INCLUDE_SORT_PREVIEW
    private SortPreviewWindow? preview;
    private readonly Dictionary<string, Sprite?> previewIcons = new(StringComparer.OrdinalIgnoreCase);
#endif

    private void SetupUi()
    {
        string root = Path.GetDirectoryName(Info.Location)!;
        editor = new RuleEditor(root, SaveProfile, message => Logger.LogWarning(message));
#if INCLUDE_SORT_PREVIEW
        preview = new SortPreviewWindow(ReadSortedPreview);
#endif
        backpackButton = new BackpackButton(OpenEditor
#if INCLUDE_SORT_PREVIEW
            , OpenPreview
#endif
        );
    }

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
        SortProfile candidates = SortProfile.Empty;
        try
        {
            candidates = InventorySortApi.LoadRuleDirectory(candidateDirectory);
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException)
        {
            Logger.LogWarning($"Could not load rule candidates from {candidateDirectory}. {error.Message}");
        }
        editor?.Open(InventorySortApi.CurrentProfile, candidates.Rules, GameItemCatalog.GetItems(), chinese);
    }

#if INCLUDE_SORT_PREVIEW
    private void OpenPreview()
    {
        previewIcons.Clear();
        preview?.Open();
    }

    private IReadOnlyList<SortPreviewEntry> ReadSortedPreview() => InventorySortApi.Sort(GameItemCatalog.GetItems())
        .Select(item => new SortPreviewEntry(item.Id, item.Name, ReadIcon(item),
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
        editor?.Dispose();
        if (inputShield) Destroy(inputShield);
#if INCLUDE_SORT_PREVIEW
        preview?.Close();
#endif
    }
}
