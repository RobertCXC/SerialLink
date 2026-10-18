# SUI 可用性报告 · 0.0.7 官方 NuGet 回归

2026-10-18，Windows / .NET 10 WPF。验证目标仍为 SUI 日常工作可用性；串口只作为 Mock 业务题材。

## 当前结论

**Tab 默认内容填充问题已在 nuget.org 正式发布的 SUI 0.0.7 中修复。** 三个业务 TabItem 没有显式 Stretch，验证程序也没有通过重新应用 Stretch 掩盖缺陷。启动、三页切换和窗口缩放后，PART_SelectedContentHost 均按默认行为填充。

Release 构建零警告零错误，**33 条宿主回归断言通过**。已检查本次 WPF 渲染截图。未发现本次覆盖范围内的新回归；这不等同于所有控件与全部交互验收通过。

主题覆盖实验仍得到白色背景：替换应用层 Surface 为 #FF242832 后，DataGrid.Background 保持 #FFFFFFFF。运行时主题切换是之前已确认的能力边界，不作为 Tab 修复失败或已承诺功能故障。

## 包来源与缓存

- NuGet 官方索引显示最新稳定版为 0.0.7；从 `https://api.nuget.org/v3/index.json` 使用独立空缓存重新下载。
- 实际加载程序集版本为 0.0.7.0，包对应提交为 `a93d9f89a1c12c6a612fea0cdbda6ce239ba4000`。
- 正式包锁文件 contentHash：`LSxMupGTtbZnnHCqqJPjexkBjrfOKFBx+4OgXDUsHCBxVlLGVEkk3/vp+LZBuZ5B5SHewshukvDOsvQ4FVEWQQ==`。
- 先前本地预发布同版本包的 contentHash 为 `uCcnDlAU7EHlfvw2ZD9cMu5dSsbI3Iwf9k2LsqCPBn7YjTsZBEXecphJWPGi7n4gPg3Qw4aLnzggsPdNVdTJXg==`，两者不同，不能以本地测试代替正式包验收。
- 项目设置 RestorePackagesPath 为仓库内 `artifacts/nuget-packages`，不影响其他工程的全局缓存；该目录被 Git 忽略。依旧是 PackageReference，没有 ProjectReference 或手工 DLL 替换。

## 本次重点检查

| 检查 | 结果 |
| --- | --- |
| 默认页面填充，无宿主本地对齐值 | 通过；DataGrid 约 534.38 DIP 高 |
| 三个 Tab 逐一切换 | 通过；内容宿主两个方向保持 Stretch |
| 使用者显式设置 Center | 通过；仍能居中，没有强制覆盖使用者配置 |
| 清除 Center 本地值 | 通过；重新选择后恢复库默认填充 |
| 1150×700 最小窗口 | 通过；Tab 保持填充、右栏未溢出 |
| 输入错误、UTF-8/HEX、行尾、连接/故障、过滤/暂停/计数、指令集合、导出 | 原有回归继续通过 |
| 10,000 帧虚拟化 | 通过；约 9 个已生成容器，单轮加载 1.57 秒；不代表长期吞吐性能已验收 |
| 应用层颜色资源替换 | 仍不支持完整主题切换；Background 保持白色，记录为能力边界 |

完整键盘链、表格编辑全路径、Popup、悬停/焦点状态矩阵、多 DPI 与长时间负载尚未全部验收，不能宣称没有其他问题。

## 证据与复跑

```powershell
pwsh -NoProfile -File scripts/Validate.ps1 -Output docs/screenshots/0.0.7
```

[原始结果](screenshots/0.0.7/validation-results.json) · [默认布局](screenshots/0.0.7/07-tab-default-layout.png) · [最小窗口](screenshots/0.0.7/08-final-minimum-window.png) · [主题观察](screenshots/0.0.7/06-theme-probe.png)

PNG 由真实 WPF Visual 渲染，不含原生标题栏与 Popup；本轮没有重新完成全部 Windows 输入自动化。窗口标题和版本标识现从实际 SUI 程序集读取，避免更新 DLL 后仍显示旧版本。

[0.0.6 历史报告](history/0.0.6/SUI-Validation-Report.md) · [缺口状态](SUI-Gaps.md) · [主题原因分析](Theme-Resource-Analysis.md)。旧截图与主题独立实验明确对应旧版本；本轮主题结果以上述 0.0.7 JSON 为准。

本轮仅修改 SerialLink 宿主、验证程序与文档，未修改 SUI 源码；相邻 SUI 手册、生成网页与 Gallery 不因本次消费端验收需要再次修改。本轮变更已按用户要求进行本地提交，未推送远程。
