# Third-party notices and asset credits

[Guide](README.md) · [简体中文](../zh_cn/THIRD_PARTY_NOTICES.md)

These notices cover the standard Release package for Inventory Rule Sorter and Inventory Container Sorter 0.1.0. Paths inside the package are relative to `InventoryRuleSorter/`. The project's original code, rule scripts and documentation are licensed under the [GNU Lesser General Public License, version 3 only](<../../LICENSE>) (`LGPL-3.0-only`). When distributing the plugins, retain copyright and license notices and provide the corresponding source as required by the license. **The third-party works below have their own terms. The project license does not cover the entire ZIP or grant commercial rights to third-party textures.**

## Bundled runtime libraries

The table lists the versions resolved by NuGet. The package includes the full copyright notices, license terms and disclaimers in `licenses/`. The corresponding files in the source repository are in `src/InventoryRuleSorter/ThirdParty/`.

| Component | Use | License and file in the package |
| --- | --- | --- |
| [Jint 4.18.2](https://www.nuget.org/packages/Jint/4.18.2) · Sebastien Ros | Direct dependency that runs JavaScript rules | BSD-2-Clause, `licenses/Jint.txt` |
| [Acornima 1.9.3](https://www.nuget.org/packages/Acornima/1.9.3) · Adam Simon | Direct dependency that parses JavaScript | BSD-3-Clause, `licenses/Acornima.txt`, including upstream notices for Esprima.NET and others. Do not use the names of the author or contributors to imply endorsement without permission. |
| [System.Runtime.CompilerServices.Unsafe 6.0.0](https://www.nuget.org/packages/System.Runtime.CompilerServices.Unsafe/6.0.0) · .NET Foundation and Contributors | Transitive dependency | MIT, `licenses/System.Runtime.CompilerServices.Unsafe.txt` |

## UI textures

**Third-party textures and their adaptations remain under their original licenses.** Both themes adapt local textures from Not Enough Items (NEI) for Casualties: Unknown. The editor atlases use cropped and rearranged images with changes to borders and colors. The container button reuses the editor's backgrounds. When sharing these works, keep the credits, sources, license links and descriptions of the changes. Use them only for noncommercial purposes and distribute adaptations under the ShareAlike terms of each original license.

| Source and credit | Use and licensing information |
| --- | --- |
| Modernity-GTNH-UI contributors | [Light panels, buttons and scrollbars](<../../resourcepacks/default/assets/inventoryrulesorter/notice.txt>). At commit `10b9e676`, [LICENSE.txt](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/LICENSE.txt) specifies [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode), while the [README badge at that commit](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/README.md#licensing) links to 3.0. |
| [Modernity-GTNH-Dark-UI](https://github.com/ModernityGTNH/Modernity-GTNH-Dark-UI#licensing) contributors | [Dark controls and color adjustments](<../../resourcepacks/modernity_dark/assets/inventoryrulesorter/notice.txt>). The upstream README specifies [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/legalcode). |
| [Applied Energistics 2](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/README.md) · © 2020 Ridanisaurus Rid, © 2013–2020 AlgorithmX2 et al. | GUI textures for switches, input fields and other controls, including adaptations. The [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/legalcode) terms for textures and models apply, not AE2's code license. |

The light theme's `controls.png` contains artwork from both Modernity and AE2. The table lists the license for each source and does not grant a separate license for the atlas as a whole. Because the license text and badge for Modernity's light assets disagree, check the upstream terms before distributing the combined atlas.

The standalone container sort icon is a fallback drawn for this project, not artwork from Inventory Bogo Sorter. See the [light icon notice](<../../resourcepacks/default/assets/inventorycontainersorter/notice.txt>), the [dark icon notice](<../../resourcepacks/modernity_dark/assets/inventorycontainersorter/notice.txt>) and `licenses/Modernity-GTNH-Sorting.txt` in the package. Inventory Bogo Sorter inspired aspects of the sorting logic. The optional `BogoSorterJar` setting only reads icons from the player's own local copy. Neither that JAR nor its icons are bundled.

## External dependencies and optional code

- **Required, installed separately:** [BepInEx 5](https://github.com/BepInEx/BepInEx/blob/cd593c47566adfe971f1d96225fa82d1864ae877/LICENSE) (reviewed version 5.4.23.3, MIT), [HarmonyX 2.9.0](https://github.com/BepInEx/HarmonyX/blob/v2.9.0/LICENSE) supplied by BepInEx (`0Harmony.dll`, MIT), and [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib) ([upstream license](https://github.com/jimmyking9999999/CUCoreLib/blob/main/LICENSE): GNU LGPL v3). The versions reviewed are not minimum requirements. CUCoreLib loads as a separate DLL. You may replace it with a modified, interface-compatible version and retain the right to reverse engineer the combined work to debug your modifications to the library. The package includes the applicable terms in `licenses/LGPL-3.0.txt` and `licenses/GPL-3.0.txt`. This does not put the main plugin under the GPL.
- **Provided by the game:** `Assembly-CSharp.dll`, UnityEngine modules, Unity UI, TextMesh Pro and [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json/blob/13.0.2/LICENSE.md) (MIT). The package does not include game or engine assemblies. The game and its assets belong to their respective rights holders. Check the modding terms of the game and distribution platform before publishing.
- **Optional NEI integration:** The standard Release includes neither the NEI plugin nor the preview code. The pagination and sprite rendering in `src/InventoryRuleSorter/Preview/SortPreviewWindow.cs` in the source repository adapt `CatalogScreen.cs` and `ItemSlot.cs` by the NEI contributors. This code retains its upstream license, **LGPL-3.0-or-later**. Debug builds enable the preview by default. Explicitly setting `IncludeSortPreview=true` also compiles it into the main DLL. If you distribute such a build, retain the file headers, notes on modifications, and the `LICENSE` and `COPYING` files in `preview-licenses/`. Provide the corresponding source and materials needed to recombine the work as required for the way you combined it. License texts alone are not enough.
- **Tests only:** Microsoft.NET.Test.Sdk 17.14.1, MSTest.TestAdapter 3.10.4 and MSTest.TestFramework 3.10.4 use the MIT License. Test tools are not part of the standard package.

## Release checklist

1. From the source repository, run `dotnet list src/InventoryRuleSorter/InventoryRuleSorter.csproj package --include-transitive` and compare the result with the table and the final ZIP. The only DLLs in the standard package should be the project's two plugins and the three runtime libraries. Do not include game, loader or test assemblies.
2. Check for the root `LICENSE`, the `licenses/` directory, these notices and both `notice.txt` files in each theme. Repeat the review whenever dependencies, textures or preview build options change.
3. On the release page, list the licenses for original code and third-party textures separately. Keep the source and original license links. Offer the complete corresponding source for that build or a link to it alongside the plugin download.
