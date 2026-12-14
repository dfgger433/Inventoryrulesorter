# Inventory Rule Sorter 交付要求

仅修改文档时，保持项目和插件的版本号不变。

每轮项目改动完成后，除非用户明确另有安排，在仓库根目录执行：

```powershell
pwsh -NoProfile -File ./scripts/Release.ps1
```

- 以这条命令完成 Release 构建、测试、生成 ZIP 和 `.sha256`、自动安装及主 DLL 校验。不能只运行 `dotnet test`、`Build.ps1` 或 Debug 安装就交付。仅在用户明确要求只出包时传 `-SkipInstall`。
- 构建、测试或出包失败时停止安装，不把旧包当成本轮产物。游戏运行时不强制关闭、不绕过安装保护；保留新包，明确说明安装未完成及原因。退出游戏后，若仍是同一份构建，用 `pwsh -NoProfile -File ./scripts/Install.ps1 -Configuration Release` 重试，并核对安装目录和发布目录的主 DLL SHA-256。自定义游戏路径时沿用原 `-GameRoot`。
- 交付回复中列出版本、ZIP 与校验文件路径、测试结果，以及安装和校验是否成功。用户已自行生成的本版产物不要重复覆盖。
