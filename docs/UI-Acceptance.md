# UI 验收记录 · SUI 0.9.0 官方包

2026-12-11，Windows / .NET 10。

- [x] `SerialLink.App` 锁定引用官方 NuGet `SUI 0.9.0`（`--locked-mode` 还原通过）。
- [x] Release 构建 0 警告 0 错误。
- [x] `SerialLink.Core.Tests` 10 项单元测试全部通过。
- [x] `ValidationRunner` 47 项真实 WPF 宿主断言通过（`docs/screenshots/0.9.0/validation-results.json`）。
- [x] SUI 0.9.0 组件落地验证：`SUI.Window`、`SUI.Border.Card`、`SUI.Text.*`、`SUIBadge`、`SUIInfoBar`、`SUIToastHost`、`SUIDialog`、`SUINumberBox`、`SUI.Switch`、`SUI.RadioButton.Pill.Compact`、`TextBoxAssist.PlaceholderText`、`SUI.DataGrid.Compact` / `Button`、`SUI.Button.Compact`。
- [x] 修复并验收：状态栏“清零计数”底边裁切、长文本换行水平截断、指令操作栏按钮换行孤立、最小窗口 `1150×700` 右栏对齐。
- [x] 10,000 帧合批加载（约 202 ms）与 ListBox 虚拟化（约 12 个容器）。
- [ ] 深色主题切换：`ThemeProbe` 复测 `0.9.0` 仍不支持应用层资源覆盖（记录为 `SUI-GAP-001`）。
- [ ] 真实物理串口 / 虚拟串口对 115200bps 持续收发与热插拔实机验收。
- [ ] 多 DPI 跨屏迁移与完整键盘焦点链矩阵。
