# SUI 缺口与问题状态 · 官方 NuGet 0.9.0

2026-12-11。以 SUI `0.9.0` 真实宿主回归及 `ThemeProbe` 实测为准；[总报告](SUI-Validation-Report.md)。

## 已解决 / 已验证项

- **SUI-GAP-002：Tab 内容默认居中——已解决并持续通过**：0.0.7 修复后在 0.9.0 下继续通过全部默认填充、切页、显式 `Center` 保留与清除恢复断言。
- **SUI-GAP-003 / 0.9.0 卡片与反馈组件**：宿主的表单卡片、横幅提示、轻提示、状态徽标、数值步进、开关、占位提示和模态弹窗已直接由 SUI 0.9.0 提供的 `SUI.Border.Card`、`SUIInfoBar`、`SUIToastHost`、`SUIBadge`、`SUINumberBox`、`SUI.Switch`、`TextBoxAssist.PlaceholderText`、`SUIDialog` 覆盖，不再需要宿主手写基础卡片与排版样式。

## 仍存在的能力边界与使用注意事项

### SUI-GAP-001：运行时应用层主题资源覆盖——仍为能力边界
- **0.9.0 实测**：通过 `ThemeProbe` 对 `SUI 0.9.0` 执行加载前/加载后两种 `Application.Resources["SUI.Brush.Surface"] = #FF242832` 覆盖，`DataGrid.Background` 仍保持 `#FFFFFFFF`，`IsFrozen` 为 `true`，与组件字典画刷为同一冻结实例。
- **结论**：若希望消费端在不修改 SUI 源码的情况下实现深色主题或运行时换肤，仍需库侧提供独立主题字典入口与动态画刷绑定；在固定浅色基线下不影响日常使用。

### SUI-NOTE-001：DataGrid 窄列内嵌 `ComboBox` 与样式匹配约定
- `SUI.DataGrid.TextBox` 的 `TargetType` 为 `TextBox`，只能赋值给 `DataGridTextColumn.EditingElementStyle`，不能赋值给 `ElementStyle`（WPF 展示态为 `TextBlock`）。
- `SUI.DataGrid.ComboBox` 内边距偏宽，在 50~60 DIP 窄列中直接放进 `CellTemplate` 会截断短文本（如 `HEX`）；放在 `CellEditingTemplate` 配合普通 `TextBlock` 展示态即可兼顾紧凑展示与完整下拉体验。

### SUI-GAP-004：可搜索友好名称串口选择器
- SUI 0.9.0 暂无内置“带输入筛选的可搜索 ComboBox”；宿主当前通过 SetupAPI 解析友好名称配合原生 `ComboBox` 展示，后续如有大量设备筛选需求可再向 SUI 提报通用 `SearchableComboBox` 需求。

## 待补测范围
- 多 DPI 动态跨屏迁移、全键盘焦点遍历（Tab/Shift+Tab/Escape）、弹出浮层与禁用/悬停组合矩阵、以及高波特率长时间真实硬件压测。
