using System;
using System.IO;
using BepInEx;
using HarmonyLib;

namespace InventoryRuleSorter;

[BepInPlugin(Guid, "Inventory Rule Sorter", "0.1.0")]
[BepInDependency(CoreLibGuid)]
[BepInDependency("casualtiesunknown.notenoughitems", BepInDependency.DependencyFlags.SoftDependency)]
internal sealed partial class SorterPlugin : BaseUnityPlugin
{
    internal const string Guid = "casualtiesunknown.inventoryrulesorter";
    internal const string CoreLibGuid = "net.cucorelib";
    private Harmony? harmony;
    private string rulesDirectory = string.Empty;

    private void Awake()
    {
        rulesDirectory = Path.Combine(Path.GetDirectoryName(Info.Location)!, "rules");
        string legacyPath = Path.Combine(Paths.ConfigPath, Guid + ".json");
        try
        {
            InventorySortApi.SetCurrentProfile(ProfileStore.LoadOrCreate(rulesDirectory, legacyPath));
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
            error is Newtonsoft.Json.JsonException || error is ArgumentException || error is InvalidDataException)
        {
            Logger.LogWarning($"Could not load sort rules from {rulesDirectory}. Using defaults. {error.Message}");
        }

        harmony = new Harmony(Guid);
        GameItemCatalog.Install(harmony);
        SetupUi();
        Logger.LogInfo("Inventory Rule Sorter is ready.");
    }

    private void SaveProfile(SortProfile profile)
    {
        ProfileStore.Save(rulesDirectory, profile);
        InventorySortApi.SetCurrentProfile(profile);
    }
}
