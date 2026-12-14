#nullable enable

namespace InventoryRuleSorter;

/// <summary>Purpose groups for vanilla items outside the equipment, tool and recipe families.</summary>
internal static class VanillaVisualGroups
{
    private const string Grains = "vanilla:09:grains";
    private const string Emergency = "vanilla:21:emergency";
    internal const string Injectors = "vanilla:22:injectors";
    internal const string Medication = "vanilla:23:medication";

    // The ordinal prefixes give sorting and outlines the same order as docs/en/VANILLA-GROUPS.md.
    internal static string? Find(ItemInfo item) => !item.IsVanilla ? null : item.Id switch
    {
        "box" or "medkit" or "toolbox" => "vanilla:01:boxes",
        "brokenbag" or "purse" or "gravbag" or "pouch" or "trashbag" or "plasticbag" or "foliagebag" => "vanilla:02:bags",
        "minibarrel" or "canteen" or "craftingbottle" or "waterbottle" or "waterjug" => "vanilla:03:liquid-containers",
        "saline" or "ringersolution" or "bloodbag" or "bloodbaghuman" => "vanilla:04:infusions",
        "pistol" or "rifle" or "makeshiftrifle" or "shotgun" => "vanilla:05:firearms",
        "smallmagazine" or "riflemagazine" or "magazinebase" or "boxof12gauge" => "vanilla:06:magazines",
        "9mmround" or "556round" or "12gauge" or "casing" => "vanilla:07:ammo",
        "sodacan" or "sodabottle" or "lemonade" or "chocolatemilk" or "milk" or "applejuice" or "icetea"
            or "energydrink" or "coffee" or "soup" => "vanilla:08:drinks",
        "cereal" or "bread" or "pancake" or "cake" or "cookies" => Grains,
        _ when item.IsVanillaCerealBowl => Grains,
        "nutrientbar" or "chocolatebar" or "candybar" or "hardcandy" or "chips" or "popcorn" => "vanilla:10:snacks",
        "paprikash" or "steak" or "pizzaslice" or "bucketofchicken" or "burger" or "pemmican" or "foliagemeal"
            or "nondescriptcan" or "dogfood" or "ketchup" => "vanilla:11:meals",
        "banana" or "geofruit" or "popfruit" or "frigiantfruit" or "glowplantfruit" or "aquapple" or "mushpear"
            or "cactusflesh" or "browncap" or "bulbskin" => "vanilla:12:produce",
        "animalflesh" or "fleshchunk" or "experimentflesh" or "blobflesh" or "internalorgans" => "vanilla:13:meat",
        "venomgland" or "bloodsac" or "bunchunk" => "vanilla:14:biomaterials",
        "roselight" or "rosepod" or "heatfernsponge" or "helluce" or "mushtail" => "vanilla:15:plants",
        "digestioncrystalshard" or "emissivecrystalshard" or "oxygencrystalshard" or "reliefcrystalshard"
            or "soothingcrystalshard" or "bloodcrystalshard" or "turbulentcrystalshard" => "vanilla:16:crystals",
        "bandage" or "sterilizedbandage" or "analgesicgauze" or "alginate" or "plasticbandage" or "rippeddressing"
            or "adhesivebandage" or "rag" => "vanilla:17:dressings",
        "tourniquet" or "medicalsuture" or "woundglue" or "tweezers" or "clottingmush" or "bruisekit"
            or "icepack" or "paincream" => "vanilla:18:wound-care",
        "disinfectant" or "alcohol" or "bleach" or "spraybottle" or "antisepticmush" => "vanilla:19:disinfection",
        "splint" or "carcasssplint" or "boneweldingtool" or "peglimb" or "steelprosthesis" or "peo" => "vanilla:20:orthopedics",
        "makeshiftlrd" or "lrd" or "aed" or "manualdefibrillator" or "chestdrain" => Emergency,
        _ when item.IsVanillaMiniFleshRebuilder => Emergency,
        "syringe" or "autoinjector" or "bloodcoagulant" or "streptokinase" or "antiserum" or "opium" or "heroin"
            or "naloxone" or "fentanyl" or "ceftriaxone" or "morphine" or "combatpen" => Injectors,
        "antirad" or "antibiotics" or "painkillers" or "naltrexone" or "amiodarone" or "sodiumnitroprusside"
            or "vasopressin" or "mindwipe" or "keratinbooster" or "antidepressants" or "sleepingpills"
            or "braingrow" or "neuralbooster" => Medication,
        "firestarter" or "lighter" or "torch" or "campfire" => "vanilla:24:fire",
        "lightbulb" or "flashlight" or "emergencylight" or "lantern" => "vanilla:25:lighting",
        "terrainscanner" or "nanotechscanner" or "geigercounter" or "rangefinder" => "vanilla:26:instruments",
        "epda" or "watch" or "mp3player" or "handcrank" => "vanilla:27:electronics",
        "spacedrain" or "filterstraw" or "liquidcentrifuge" => "vanilla:28:liquid-processing",
        "climbingrope" or "grapplinghook" or "scaffoldingpack" or "sleepingbag" => "vanilla:29:camping",
        "drillrepairkit" or "blueprint" or "lockpickingkit" or "dynamite" => "vanilla:30:engineering",
        "aichip" or "kineticchip" or "regenerationchip" or "rejuvenationchip" or "swapchip" or "capacitorchip"
            or "exposedcore" or "cryogeniccore" => "vanilla:31:chips-cores",
        "nopopcorn" or "bucketofnochicken" => "vanilla:32:packaging",
        "present" or "plushie" => "vanilla:33:gifts",
        "smallbattery" or "mediumbattery" or "largebattery" => "vanilla:34:batteries",
        _ when item.IsBatteryUpgrade => "vanilla:34:batteries",
        _ => null,
    };
}
