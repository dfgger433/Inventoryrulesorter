using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;

namespace InventoryRuleSorter;

[BepInPlugin(Guid, "Inventory Rule Sorter", "0.1.0")]
[BepInDependency(CoreLibGuid)]
[BepInDependency("casualtiesunknown.notenoughitems", BepInDependency.DependencyFlags.SoftDependency)]
internal sealed partial class SorterPlugin : BaseUnityPlugin
{
    internal const string Guid = "casualtiesunknown.inventoryrulesorter";
    internal const string CoreLibGuid = "net.cucorelib";
    private static ConfigEntry<bool>? groupOutlines;
    private static ConfigEntry<bool>? debugLogging;
    internal static bool ShowGroupOutlines => groupOutlines?.Value == true;
    internal static bool DebugLogging => debugLogging?.Value == true;
    private Harmony? harmony;
    private string rulesDirectory = string.Empty;

    private void Awake()
    {
        string pluginDirectory = Path.GetDirectoryName(Info.Location)!;
        groupOutlines = Config.Bind("Debug", "ShowGroupOutlines", false, "Outline the active sorting groups in the inventory preview and NEI catalog.");
        debugLogging = Config.Bind("Debug", "DebugLogging", false, "Create a debug folder next to the plugin DLL and store material grouping and sorting logs.");
        SortDebugLogger.Configure(pluginDirectory, DebugLogging, message => Logger.LogWarning(message));
        rulesDirectory = Path.Combine(pluginDirectory, "rules");
        try
        {
            InventorySortApi.SetCurrentProfile(ProfileStore.LoadWithDefaults(rulesDirectory));
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
            error is Newtonsoft.Json.JsonException || error is ArgumentException || error is InvalidDataException)
        {
            Logger.LogWarning($"Could not load sort rules from {rulesDirectory}. Keeping the input order. {error.Message}");
        }

        harmony = new Harmony(Guid);
        GameItemCatalog.Install(harmony);
        NeiGroupOutlines.Install(harmony, message => Logger.LogWarning(message));
        SetupUi();
        Logger.LogInfo("Inventory Rule Sorter is ready.");
    }

    private void SaveProfile(SortProfile profile)
    {
        ProfileStore.Save(rulesDirectory, profile);
        InventorySortApi.SetCurrentProfile(profile);
    }
}
