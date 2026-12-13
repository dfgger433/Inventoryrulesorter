#nullable enable

namespace InventoryRuleSorter;

/// <summary>Purpose groups for vanilla items outside the equipment, tool and recipe families.</summary>
internal static class VanillaVisualGroups
{
    private const string Grains = "vanilla:05:grains";
    private const string Emergency = "vanilla:18:emergency";
    internal const string Injectors = "vanilla:19:injectors";
    internal const string Medication = "vanilla:20:medication";

    // The ordinal prefixes give sorting and outlines the same order as docs/VANILLA-GROUPS.md.
    internal static string? Find(ItemInfo item) => !item.IsVanilla ? null : item.Id switch
    {
        "box" or "medkit" or "toolbox" => "vanilla:01:boxes",
        "brokenbag" or "purse" or "gravbag" or "pouch" or "trashbag" or "plasticbag" or "foliagebag" => "vanilla:02:bags",
        "minibarrel" or "canteen" or "craftingbottle" or "waterbottle" or "waterjug" => "vanilla:03:liquid-containers",
        "sodacan" or "sodabottle" or "lemonade" or "chocolatemilk" or "milk" or "applejuice" or "icetea"
            or "energydrink" or "coffee" or "soup" => "vanilla:04:drinks",
        "cereal" or "bread" or "pancake" or "cake" or "cookies" => Grains,
        _ when item.IsVanillaCerealBowl => Grains,
        "nutrientbar" or "chocolatebar" or "candybar" or "hardcandy" or "chips" or "popcorn" => "vanilla:06:snacks",
        "paprikash" or "steak" or "pizzaslice" or "bucketofchicken" or "burger" or "pemmican" or "foliagemeal"
            or "nondescriptcan" or "dogfood" or "ketchup" => "vanilla:07:meals",
        "banana" or "geofruit" or "popfruit" or "frigiantfruit" or "glowplantfruit" or "aquapple" or "mushpear"
            or "cactusflesh" or "browncap" or "bulbskin" => "vanilla:08:produce",
        "animalflesh" or "fleshchunk" or "experimentflesh" or "blobflesh" or "internalorgans" => "vanilla:09:meat",
        "venomgland" or "bloodsac" or "bunchunk" => "vanilla:10:biomaterials",
        "roselight" or "rosepod" or "heatfernsponge" or "helluce" or "mushtail" => "vanilla:11:plants",
        "digestioncrystalshard" or "emissivecrystalshard" or "oxygencrystalshard" or "reliefcrystalshard"
            or "soothingcrystalshard" or "bloodcrystalshard" or "turbulentcrystalshard" => "vanilla:12:crystals",
        "bandage" or "sterilizedbandage" or "analgesicgauze" or "alginate" or "plasticbandage" or "rippeddressing"
            or "adhesivebandage" or "rag" => "vanilla:13:dressings",
        "tourniquet" or "medicalsuture" or "woundglue" or "tweezers" or "clottingmush" or "bruisekit"
            or "icepack" or "paincream" => "vanilla:14:wound-care",
        "disinfectant" or "alcohol" or "bleach" or "spraybottle" or "antisepticmush" => "vanilla:15:disinfection",
        "splint" or "carcasssplint" or "boneweldingtool" or "peglimb" or "steelprosthesis" or "peo" => "vanilla:16:orthopedics",
        "saline" or "ringersolution" or "bloodbag" or "bloodbaghuman" => "vanilla:17:infusions",
        "makeshiftlrd" or "lrd" or "aed" or "manualdefibrillator" or "chestdrain" => Emergency,
        _ when item.IsVanillaMiniFleshRebuilder => Emergency,
        "syringe" or "autoinjector" or "bloodcoagulant" or "streptokinase" or "antiserum" or "opium" or "heroin"
            or "naloxone" or "fentanyl" or "ceftriaxone" or "morphine" or "combatpen" => Injectors,
        "antirad" or "antibiotics" or "painkillers" or "naltrexone" or "amiodarone" or "sodiumnitroprusside"
            or "vasopressin" or "mindwipe" or "keratinbooster" or "antidepressants" or "sleepingpills"
            or "braingrow" or "neuralbooster" => Medication,
        "firestarter" or "lighter" or "torch" or "campfire" => "vanilla:21:fire",
        "lightbulb" or "flashlight" or "emergencylight" or "lantern" => "vanilla:22:lighting",
        "terrainscanner" or "nanotechscanner" or "geigercounter" or "rangefinder" => "vanilla:23:instruments",
        "epda" or "watch" or "mp3player" or "handcrank" => "vanilla:24:electronics",
        "spacedrain" or "filterstraw" or "liquidcentrifuge" => "vanilla:25:liquid-processing",
        "climbingrope" or "grapplinghook" or "scaffoldingpack" or "sleepingbag" => "vanilla:26:camping",
        "drillrepairkit" or "blueprint" or "lockpickingkit" or "dynamite" => "vanilla:27:engineering",
        "aichip" or "kineticchip" or "regenerationchip" or "rejuvenationchip" or "swapchip" or "capacitorchip"
            or "exposedcore" or "cryogeniccore" => "vanilla:28:chips-cores",
        "pistol" or "rifle" or "makeshiftrifle" or "shotgun" => "vanilla:29:firearms",
        "smallmagazine" or "riflemagazine" or "magazinebase" or "boxof12gauge" => "vanilla:30:magazines",
        "9mmround" or "556round" or "12gauge" or "casing" => "vanilla:31:ammo",
        "nopopcorn" or "bucketofnochicken" => "vanilla:32:packaging",
        "present" or "plushie" => "vanilla:33:gifts",
        "smallbattery" or "mediumbattery" or "largebattery" => "vanilla:34:batteries",
        _ when item.IsBatteryUpgrade => "vanilla:34:batteries",
        _ => null,
    };
}
