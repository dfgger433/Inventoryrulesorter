# Purpose groups for remaining vanilla items

[Guide](README.md) · [简体中文](../zh_cn/VANILLA-GROUPS.md)

The table lists candidate groups for vanilla items only. The [default visual rule](VISUAL-SIMILARITY.md) checks equipment, tools, storage containers and liquid containers first. It groups a remaining vanilla item by purpose only if the item has no [recipe dependency family](MATERIAL-RECIPE.md) (`item.materialGroup === null`) and has a candidate group (`item.vanillaGroup !== null`).

The mini flesh rebuilder belongs to first aid and resuscitation, not tools or storage containers. A cereal bowl or medicine can have liquid capacity and contents without counting as a liquid container. The batteries group includes the three listed sizes and any vanilla battery upgrades identified by the recipe index.

Each row is a separate visual group. Sorting and outlines follow the same row order. Matching uses vanilla IDs, not localized names. Purpose groups leave material properties, recipe relationships and tags unchanged. The English descriptions below are paired with the IDs used for matching.

| Group | Count | Items |
| --- | ---: | --- |
| Boxes and cases | 3 | Cardboard box (`box`), medical kit (`medkit`), toolbox (`toolbox`) |
| Bags and pouches | 7 | Damaged backpack (`brokenbag`), purse (`purse`), gravity bag (`gravbag`), pouch (`pouch`), garbage bag (`trashbag`), plastic bag (`plasticbag`), plant fiber bag (`foliagebag`) |
| Liquid containers | 5 | Mini barrel (`minibarrel`), canteen (`canteen`), makeshift bottle (`craftingbottle`), water bottle (`waterbottle`), water jug (`waterjug`) |
| IV and blood bags | 4 | IV bag (`saline`), small IV bag (`ringersolution`), blood bag (`bloodbag`), red blood bag (`bloodbaghuman`) |
| Firearms | 4 | Pistol (`pistol`), rifle (`rifle`), makeshift rifle (`makeshiftrifle`), pump-action shotgun (`shotgun`) |
| Magazines and ammo boxes | 4 | Pistol magazine (`smallmagazine`), rifle magazine (`riflemagazine`), magazine base (`magazinebase`), box of 12-gauge shells (`boxof12gauge`) |
| Ammunition and casings | 4 | 9 mm round (`9mmround`), 5.56 mm round (`556round`), 12-gauge buckshot (`12gauge`), casing (`casing`) |
| Drinks and soup | 10 | Can of soda (`sodacan`), bottle of soda (`sodabottle`), can of lemonade (`lemonade`), bottle of chocolate milk (`chocolatemilk`), milk carton (`milk`), apple juice carton (`applejuice`), bottle of iced tea (`icetea`), can of energy drink (`energydrink`), cup of coffee (`coffee`), bowl of soup (`soup`) |
| Grains and baked goods | 6 | Cereal flakes (`cereal`), bowl of cereal (`bowlofcereal`), bread (`bread`), pancake (`pancake`), cake (`cake`), box of cookies (`cookies`) |
| Snacks | 6 | Nutrient bar (`nutrientbar`), chocolate bar (`chocolatebar`), candy bar (`candybar`), hard candy (`hardcandy`), chips (`chips`), popcorn (`popcorn`) |
| Meals and canned food | 10 | Fish paprikash (`paprikash`), steak (`steak`), pizza slice (`pizzaslice`), bucket of fried chicken (`bucketofchicken`), burger (`burger`), pemmican (`pemmican`), leaf meal (`foliagemeal`), unlabeled can (`nondescriptcan`), dog food (`dogfood`), bottle of ketchup (`ketchup`) |
| Fresh fruit and ingredients | 10 | Banana (`banana`), geofruit (`geofruit`), popfruit (`popfruit`), frost fruit (`frigiantfruit`), glowing fruit (`glowplantfruit`), water reed fruit (`aquapple`), water reed berry (`mushpear`), cactus flesh (`cactusflesh`), brown mushroom cap (`browncap`), popfruit skin (`bulbskin`) |
| Flesh and organs | 5 | Animal flesh (`animalflesh`), large chunk of flesh (`fleshchunk`), yellow flesh (`experimentflesh`), gelatinous flesh (`blobflesh`), cluster of internal organs (`internalorgans`) |
| Biological materials | 3 | Venom gland (`venomgland`), blood sac (`bloodsac`), clotting mushroom chunk (`bunchunk`) |
| Special plants | 5 | Glowing rose (`roselight`), glowing rose pod (`rosepod`), heat fern spore sac (`heatfernsponge`), purple spice herb (`helluce`), sleep-inducing tail (`mushtail`) |
| Crystal shards | 7 | Digestive (`digestioncrystalshard`), luminous (`emissivecrystalshard`), oxygen-rich (`oxygencrystalshard`), pain-relieving (`reliefcrystalshard`), soothing (`soothingcrystalshard`), blood-forming (`bloodcrystalshard`), turbulent (`turbulentcrystalshard`) |
| Bandages and dressings | 8 | Bandage (`bandage`), sterilized bandage (`sterilizedbandage`), medical bandage (`analgesicgauze`), alginate bandage (`alginate`), plastic bandage (`plasticbandage`), torn bandage (`rippeddressing`), adhesive bandage (`adhesivebandage`), old cloth strip (`rag`) |
| Wound care | 8 | Tourniquet (`tourniquet`), medical suture (`medicalsuture`), bottle of wound glue (`woundglue`), tweezers (`tweezers`), clotting paste (`clottingmush`), bruise treatment kit (`bruisekit`), ice pack (`icepack`), bottle of pain relief cream (`paincream`) |
| Cleaning and disinfection | 5 | Bottle of disinfectant (`disinfectant`), bottle of alcohol (`alcohol`), bottle of bleach (`bleach`), spray bottle (`spraybottle`), antiseptic paste (`antisepticmush`) |
| Orthopedics and prosthetics | 6 | Splint (`splint`), insect carcass splint (`carcasssplint`), bone welder (`boneweldingtool`), wooden prosthesis (`peglimb`), steel prosthesis (`steelprosthesis`), dexterity-enhancing prosthesis (`peo`) |
| First aid and resuscitation | 6 | Makeshift local resuscitation device (`makeshiftlrd`), local resuscitation device (`lrd`), automated external defibrillator (`aed`), manual defibrillator (`manualdefibrillator`), mini flesh rebuilder (`minifleshrebuilder`), chest drain (`chestdrain`) |
| Syringes and injection pens | 12 | Syringe (`syringe`), auto-injector (`autoinjector`), coagulant syringe (`bloodcoagulant`), streptokinase syringe (`streptokinase`), antiserum syringe (`antiserum`), opium syringe (`opium`), heroin syringe (`heroin`), naloxone syringe (`naloxone`), fentanyl syringe (`fentanyl`), ceftriaxone syringe (`ceftriaxone`), morphine syringe (`morphine`), combat pen (`combatpen`) |
| Medicine bottles and boxes | 13 | Anti-radiation pills (`antirad`), antibiotics (`antibiotics`), painkillers (`painkillers`), naltrexone (`naltrexone`), amiodarone (`amiodarone`), sodium nitroprusside (`sodiumnitroprusside`), vasopressin (`vasopressin`), mind wipe (`mindwipe`), keratin booster (`keratinbooster`), antidepressants (`antidepressants`), box of sleeping pills (`sleepingpills`), brain growth booster (`braingrow`), neural booster (`neuralbooster`) |
| Fire starting and heat sources | 4 | Fire starter (`firestarter`), lighter (`lighter`), torch (`torch`), campfire (`campfire`) |
| Lighting | 4 | Light bulb (`lightbulb`), flashlight (`flashlight`), emergency flashlight (`emergencylight`), lantern (`lantern`) |
| Detection and measurement | 4 | Terrain scanner (`terrainscanner`), nanotech scanner (`nanotechscanner`), Geiger counter (`geigercounter`), rangefinder (`rangefinder`) |
| Portable electronics | 4 | Electronic PDA (`epda`), digital watch (`watch`), MP3 player (`mp3player`), hand-crank charger (`handcrank`) |
| Liquid processing | 3 | Space drain (`spacedrain`), filter straw (`filterstraw`), liquid centrifuge (`liquidcentrifuge`) |
| Climbing and camping | 4 | Climbing rope (`climbingrope`), grappling hook launcher (`grapplinghook`), scaffolding kit (`scaffoldingpack`), sleeping bag (`sleepingbag`) |
| Engineering and repairs | 4 | Drill pod repair kit (`drillrepairkit`), blueprint (`blueprint`), lockpicking kit (`lockpickingkit`), stick of dynamite (`dynamite`) |
| Chips and cores | 8 | Micro AI chip (`aichip`), momentum coupling chip (`kineticchip`), REL hyper-regeneration amplifier chip (`regenerationchip`), 0.0.7 emergency regeneration chip (`rejuvenationchip`), 0.2.9 consciousness transfer chip (`swapchip`), micro monolithic capacitor (`capacitorchip`), exposed core (`exposedcore`), cryogenic core (`cryogeniccore`) |
| Empty packaging | 2 | Empty popcorn tub (`nopopcorn`), empty fried chicken bucket (`bucketofnochicken`) |
| Gifts and toys | 2 | Present (`present`), plush toy (`plushie`) |
| Batteries | 3 | Small battery (`smallbattery`), medium battery (`mediumbattery`), large battery (`largebattery`) |
