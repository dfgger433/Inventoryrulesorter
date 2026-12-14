# 第三方许可与素材来源

[文档首页](README.md) · [English](../en/THIRD_PARTY_NOTICES.md)

适用于 Inventory Rule Sorter 与 Inventory Container Sorter 0.1.0 的标准 Release 包。本文的包内路径均相对 `InventoryRuleSorter/`。项目原创代码、规则脚本和文档采用 [GNU LGPL 第 3 版](<../../LICENSE>)（`LGPL-3.0-only`）。分发插件时须保留版权和许可声明，并按许可要求提供对应源码。**下列第三方作品适用各自的条款。项目许可不涵盖整个 ZIP，也不授予第三方材质的商用权。**

## 随包运行库

下表按 NuGet 解析版本列出。发行包保留 `licenses/` 中的完整版权、许可条件和免责声明。源码中的对应文本在 `src/InventoryRuleSorter/ThirdParty/`。

| 组件 | 使用方式 | 许可及包内文件 |
| --- | --- | --- |
| [Jint 4.18.2](https://www.nuget.org/packages/Jint/4.18.2) · Sebastien Ros | 直接引用，执行 JavaScript 规则 | BSD-2-Clause，`licenses/Jint.txt` |
| [Acornima 1.9.3](https://www.nuget.org/packages/Acornima/1.9.3) · Adam Simon | 直接引用，解析 JavaScript | BSD-3-Clause，`licenses/Acornima.txt`，含 Esprima.NET 等上游说明。不得擅用作者或贡献者名义背书。 |
| [System.Runtime.CompilerServices.Unsafe 6.0.0](https://www.nuget.org/packages/System.Runtime.CompilerServices.Unsafe/6.0.0) · .NET Foundation and Contributors | 传递依赖 | MIT，`licenses/System.Runtime.CompilerServices.Unsafe.txt` |

## 界面材质

**第三方材质及其适配部分沿用各自的原协议。** 两套主题经《未知伤亡》Not Enough Items（NEI）的本地材质适配而来。编辑器图集包含裁切、重排、边框调整和配色修改；容器按钮复用编辑器的背景。分享时须保留署名、来源、许可链接和修改说明，仅作非商业使用，并按各原协议的相同方式共享条款发布改编作品。

| 来源与署名 | 使用位置及许可依据 |
| --- | --- |
| Modernity-GTNH-UI 贡献者 | [亮色面板、按钮及滚动条](<../../resourcepacks/default/assets/inventoryrulesorter/notice.txt>)。提交 `10b9e676` 的 [LICENSE.txt](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/LICENSE.txt) 为 [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode)，[同提交的 README 徽章](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/README.md#licensing) 链接到 3.0。 |
| [Modernity-GTNH-Dark-UI](https://github.com/ModernityGTNH/Modernity-GTNH-Dark-UI#licensing) 贡献者 | [暗色控件及调色说明](<../../resourcepacks/modernity_dark/assets/inventoryrulesorter/notice.txt>)。上游 README 标示 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/legalcode)。 |
| [Applied Energistics 2](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/README.md) · © 2020 Ridanisaurus Rid、© 2013–2020 AlgorithmX2 et al. | 开关、输入框等 GUI 贴图及其适配，按贴图与模型条款 [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/legalcode)，不是 AE2 的代码许可。 |

亮色 `controls.png` 同时包含 Modernity 和 AE2 图案。上表按来源分别列明原协议，不对整张图集另行授权。Modernity 亮色素材的许可正文与徽章标注不一致，分发混合图集时请核对上游条款。

独立的容器整理图标是项目自绘的备用图，不是 Inventory Bogo Sorter 的图案。见[亮色图标](<../../resourcepacks/default/assets/inventorycontainersorter/notice.txt>)、[暗色图标](<../../resourcepacks/modernity_dark/assets/inventorycontainersorter/notice.txt>)及包内 `licenses/Modernity-GTNH-Sorting.txt`。Inventory Bogo Sorter 提供排序思路参考；可选的 `BogoSorterJar` 只从玩家本机读取图标，不随包提供该 JAR 或其图标。

## 外部依赖与可选代码

- **必需，另行安装：** [BepInEx 5](https://github.com/BepInEx/BepInEx/blob/cd593c47566adfe971f1d96225fa82d1864ae877/LICENSE)（核对版本 5.4.23.3，MIT）、其提供的 [HarmonyX 2.9.0](https://github.com/BepInEx/HarmonyX/blob/v2.9.0/LICENSE)（`0Harmony.dll`，MIT）和 [CUCoreLib](https://github.com/jimmyking9999999/CUCoreLib)（[上游许可](https://github.com/jimmyking9999999/CUCoreLib/blob/main/LICENSE)为 GNU LGPL v3）。这些核对版本不是最低版本要求。CUCoreLib 作为独立 DLL 加载，可用接口兼容的修改版替换；保留为调试其修改而进行逆向工程的权利。包内 `licenses/LGPL-3.0.txt` 和 `licenses/GPL-3.0.txt` 提供相应条款，不表示主插件改用 GPL。
- **游戏提供：** `Assembly-CSharp.dll`、UnityEngine 各模块、Unity UI、TextMesh Pro 及 [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json/blob/13.0.2/LICENSE.md)（MIT）。未打包游戏或引擎程序集；游戏及其资源仍归各权利人，发布前另核对游戏与分发平台的 Mod 条款。
- **NEI 可选联动：** 标准 Release 不含 NEI 插件或预览代码。源码 `src/InventoryRuleSorter/Preview/SortPreviewWindow.cs` 的分页与精灵绘制改编自 NEI 贡献者的 `CatalogScreen.cs` 和 `ItemSlot.cs`，沿用上游的 **LGPL-3.0-or-later**。Debug 默认启用该预览；显式设置 `IncludeSortPreview=true` 也会将其编入主 DLL。分发这类构建时保留文件头、修改说明与 `preview-licenses/` 下的 `LICENSE`、`COPYING`，并按实际组合方式提供相应源码和重新组合所需材料，不能只附许可文本。
- **仅测试：** Microsoft.NET.Test.Sdk 17.14.1、MSTest.TestAdapter 与 MSTest.TestFramework 3.10.4 采用 MIT，测试工具不随标准包发布。

## 出包复核

1. 用 `dotnet list src/InventoryRuleSorter/InventoryRuleSorter.csproj package --include-transitive` 对比上表和最终 ZIP。标准包应只有两个本项目 DLL 与三项运行库，不含游戏、加载器或测试程序集。
2. 确认根目录 `LICENSE`、`licenses/`、本清单和两个主题各自的两份 `notice.txt` 齐全。更换依赖、材质或预览编译选项后要重新核对，不能沿用旧结论。
3. 发布页分别标明原创代码与第三方材质的许可，保留来源和原协议链接。在插件下载处一并提供对应版本的完整源码或其下载链接。
