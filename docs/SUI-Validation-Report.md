# SUI 可用性报告 · 0.9.0 官方 NuGet 回归

2026-12-11，Windows / .NET 10 WPF。本轮将宿主升级至 **SUI 0.9.0** 官方 NuGet 包并补全业务侧 P0 功能，全面验收 SUI 0.9.0 新增控件、样式密度、布局边界与主题机制。

## 当前结论

- Release 构建 **0 警告 0 错误**。
- **10 项 `SerialLink.Core.Tests` 单元测试全部通过**（载荷解析、多编码、分包、串行调度、旧配置兼容）。
- **47 项真实 WPF 宿主回归断言全部通过**（`SUI.dll` 程序集版本 `0.9.0.0`），已目视核对关键分辨率与场景截图。
- **新覆盖的 SUI 0.9.0 组件全部可用**：`SUI.Window`、`SUI.Border.Card`、`SUI.Text.SectionHeader` / `Caption`、`SUIBadge`（Neutral / Success / Danger / Info）、`SUIInfoBar`（Compact 告警横幅）、`SUIToastHost`（非阻塞轻提示）、`SUIDialog`、`SUINumberBox`、`SUI.Switch`、`SUI.RadioButton.Pill.Compact`、`TextBoxAssist.PlaceholderText`、`SUI.Button.Compact` / `Primary.Compact`、`SUI.DataGrid.Compact` / `CheckBox` / `TextBox` / `ComboBox` / `Button.Primary`。
- **主题能力边界（`SUI-GAP-001`）**：经 `ThemeProbe` 在 SUI 0.9.0 下复测（加载前后两种顺序），`DataGrid.Background` 仍保持 `#FFFFFFFF`，共享画刷处于冻结态。动态换肤仍需使用独立主题机制或源码定制，不作为 0.9.0 回归故障。

## 重点验证项与观测

| 检查项目 | 结果 | 实测观测 / 备注 |
| --- | --- | --- |
| TabControl 默认内容拉伸 | 通过 | 无需宿主本地对齐属性，切换与缩放置中/恢复均正常 |
| ListBox 10,000 帧虚拟化 | 通过 | 仅实现约 12 个容器，合批加载 10,000 帧耗时约 202 ms |
| 长文本自动换行 | 通过 | `Wrap=True` 时禁用水平滚动并移除 `MaxWidth` 限制，无右侧截断 |
| 状态栏 & 紧凑按钮 | 通过 | 使用 `SUI.Button.Compact` 与 `Auto` 行高，无底部裁切 |
| `SUIBadge` / `SUIInfoBar` / `SUIToastHost` | 通过 | 语义颜色、展开关闭、堆叠通知均符合预期 |
| `SUINumberBox` & `SUI.Switch` | 通过 | 范围限制、双向绑定、禁用态显示清晰 |
| `SUI.DataGrid.Compact` 与行内按钮 | 通过 | 注意 `DataGridTextColumn.ElementStyle` 对应 `TextBlock`，仅 `EditingElementStyle` 可绑定 `SUI.DataGrid.TextBox`；`SUI.DataGrid.ComboBox` 建议放在 `CellEditingTemplate` 中避免窄列静态截断 |
| 1150×700 / 1366×768 / 1600×900 / 最大化 | 通过 | 最小窗口三栏与底栏无溢出裁切 |
| 应用层覆盖 `SUI.Brush.Surface` | 边界未变 | `DataGrid.Background` 仍为 `#FFFFFFFF`（见 `ThemeProbe` 实测） |

## 截图与复跑

```powershell
dotnet test SerialLink.sln -c Release
pwsh -NoProfile -File scripts/Validate.ps1 -Output docs/screenshots/0.9.0
```

- [原始结果 JSON](screenshots/0.9.0/validation-results.json)
- [默认基线](screenshots/0.9.0/01-baseline.png) · [HEX 校验](screenshots/0.9.0/02-invalid-hex.png) · [长文本换行](screenshots/0.9.0/03-long-text.png) · [告警横幅与 Toast](screenshots/0.9.0/06-alert-and-badge.png) · [最小窗口 1150×700](screenshots/0.9.0/08-final-minimum-window.png)

> 注：0.0.7 时期归档报告与截图保留在 [screenshots/0.0.7](screenshots/0.0.7) 与 [history/](history/)；本轮另行注意使用 `RenderTargetBitmap.Render(root)` 直接 1:1 采集，避免 `VisualBrush` 在窗口缩小时因动画/浮层边界导致整屏水平缩放失真。
