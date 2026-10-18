# SUI 0.0.7 本地 NuGet Tab 布局回归

2026-10-18，Windows / .NET 10 WPF。此记录只更新 Tab 布局结论，0.0.6 既有报告与主题分析保留为历史证据，主题能力不在本次范围。

应用已通过 PackageReference 升级到 SUI 0.0.7，锁文件同步；安装来源为相邻 SUI 仓库生成的 `artifacts/SUI.0.0.7.nupkg`，不是 ProjectReference，也尚非 nuget.org 公开发布包。

包 SHA256：`3F735DA78027E37118DBF12FF07CDE8052A97E7D4758E603BD105C21D547BE59`。锁文件 contentHash：`uCcnDlAU7EHlfvw2ZD9cMu5dSsbI3Iwf9k2LsqCPBn7YjTsZBEXecphJWPGi7n4gPg3Qw4aLnzggsPdNVdTJXg==`。

移除 MainWindow 三个 TabItem 上两个方向的显式 Stretch。真实宿主回归确认没有本地对齐属性，WPF 最终 `PART_SelectedContentHost` 两个方向均 Stretch。1500×900 时 DataGrid 高 534.38 DIP；1150×700 时 334.38 DIP；恢复原尺寸后回到 534.38 DIP。三页往返切换正常。

SUI `samples/SUI.TabLayoutChecks` 同时执行最小布局与真实 SerialLink MainWindow 回归，共 53 条断言通过。SerialLink 原有验证程序已移除人为设置 Center 基线和重新应用 Stretch 的步骤，改为验证默认填充；`pwsh -NoProfile -File scripts/Validate.ps1 -Output artifacts/sui-0.0.7-regression` 共 26 条断言通过，构建 0 警告、0 错误。该目录保存当前运行截图与 JSON，不覆盖旧版报告截图。

公开发布后，需要从 nuget.org 使用干净缓存重新还原同版包，再运行上述验证。当前结论为“本地新 NuGet 包回归通过”，不宣称公开发布验收已完成。

## 官方发布包复验已完成

上述为历史本地包记录；本次已从 nuget.org 干净缓存下载正式包。正式包与本地包哈希不同，锁文件已更新至正式包。33 条宿主断言通过，见 [当前总报告](SUI-Validation-Report.md) 和 [结果](screenshots/0.0.7/validation-results.json)。
