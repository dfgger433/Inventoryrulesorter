using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using BepInEx;
using HarmonyLib;
using InventoryRuleSorter;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InventoryContainerSorter;

[BepInPlugin(Guid, "Inventory Container Sorter", "0.12.1")]
[BepInDependency("casualtiesunknown.inventoryrulesorter", "0.12.1")]
internal sealed class ContainerPlugin : BaseUnityPlugin
{
    private const string Guid = "casualtiesunknown.inventorycontainersorter";
    private readonly ConditionalWeakTable<Container, ContainerOrder> orders = new();
    private static ContainerPlugin? active;
    private Harmony? harmony;
    private ContainerOptions options = null!;
    private SortButton button = null!;

    private void Awake()
    {
        options = new ContainerOptions(Config);
        button = new SortButton(Path.GetDirectoryName(Info.Location)!, SorterPlugin.TexturePack, message => Logger.LogWarning(message));
        harmony = new Harmony(Guid);
        harmony.Patch(AccessTools.Method(typeof(PlayerCamera), nameof(PlayerCamera.RepopulateContainer)),
            postfix: new HarmonyMethod(typeof(ContainerPlugin), nameof(ArrangeButtons))
            {
                priority = Priority.First,
                before = new[] { "org.bepinex.plugins.qol.containerstacking" }
            });
        harmony.Patch(AccessTools.Method(typeof(PlayerCamera), "HandleDragging"),
            prefix: new HarmonyMethod(typeof(ContainerPlugin), nameof(AllowDragging)));
    }

    private void OnEnable()
    {
        active = this;
        ContainerOptions.Active = options;
    }

    private void OnDisable()
    {
        if (active != this) return;
        active = null;
        ContainerOptions.Active = null;
    }

    private void OnDestroy()
    {
        harmony?.UnpatchSelf();
        button?.Dispose();
    }

    private static bool Visible(GameObject obj) => obj && obj.activeInHierarchy;

    private static bool CanSort(PlayerCamera camera) => camera && camera.isActiveAndEnabled && camera.body &&
        camera.body.alive && camera.body.conscious && !camera.dragItem && camera.currentContainer &&
        Visible(camera.containerMenu) && camera.containerText && camera.containerText.isActiveAndEnabled &&
        WorldGeneration.world && !WorldGeneration.world.cutsceneActive && !PauseHandler.paused &&
        !SettingsMenu.instance && !ScrollableText.textExists && !(ConsoleScript.instance && ConsoleScript.instance.active) &&
        !(MinigameBase.main && MinigameBase.main.currentMinigame) &&
        !(LiquidTransfer.instance && LiquidTransfer.instance.isActiveAndEnabled) &&
        !Visible(camera.tradeMenu) && !Visible(camera.craftingPanel) && !Visible(camera.itemCustomizer) && !Visible(camera.woundView);

    private static bool AllowDragging(PlayerCamera __instance) => active == null || __instance != PlayerCamera.main ||
        !CanSort(__instance) || !active.button.OwnsPointer(__instance);

    private void LateUpdate()
    {
        var key = options.Key.Value;
        if (key == KeyCode.None || key == KeyCode.Escape || !Input.GetKeyDown(key)) return;
        var camera = PlayerCamera.main;
        if (!CanSort(camera) || GUIUtility.keyboardControl != 0) return;
        var focus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        if (focus && (focus!.GetComponent<InputField>() || focus.GetComponent<TMP_InputField>())) return;
        Sort(camera);
    }

    private void OnGUI()
    {
        var camera = PlayerCamera.main;
        if (CanSort(camera) && button.Draw(camera, options.Key.Value)) Sort(camera);
    }

    private void Sort(PlayerCamera camera)
    {
        var container = camera.currentContainer;
        var items = new List<Item>(container.transform.childCount);
        foreach (Transform child in container.transform)
            if (child.TryGetComponent<Item>(out var item)) items.Add(item);
        if (items.Count < 2) return;

        try
        {
            var order = ContainerOrder.Create(items, GameItemCatalog.Describe, item => item.GetInstanceID(), options.Reverse.Value);
            if (!container || camera.currentContainer != container) return;
            orders.Remove(container);
            orders.Add(container, order);
            camera.RepopulateContainer();
        }
        catch (Exception error)
        {
            Logger.LogWarning($"Could not sort the open container: {error}");
        }
    }

    // Only the local view changes. Leave all Item objects and parent relationships to the game/network.
    private static void ArrangeButtons(PlayerCamera __instance)
    {
        var container = __instance.currentContainer;
        if (active == null || __instance != PlayerCamera.main || !container ||
            !active.orders.TryGetValue(container, out var order)) return;
        var buttons = __instance.containerUnloadButtons;
        if (buttons.Count < 2) return;
        var slots = new RectTransform[buttons.Count];
        var positions = new Vector2[buttons.Count];
        var ids = new int[buttons.Count];
        for (int i = 0; i < buttons.Count; i++)
        {
            var obj = buttons[i];
            if (!obj || obj.transform is not RectTransform slot || !obj.TryGetComponent<InvButton>(out var inv) ||
                !inv.refItem || inv.refItem.transform.parent != container.transform) return;
            slots[i] = slot;
            positions[i] = slot.anchoredPosition;
            ids[i] = inv.refItem.GetInstanceID();
        }

        var indices = order.Permutation(ids);
        for (int i = 0; i < indices.Length; i++)
        {
            var slot = slots[indices[i]];
            slot.anchoredPosition = positions[i];
            buttons[i] = slot.gameObject;
        }
    }
}
