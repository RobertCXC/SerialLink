# SUI 日常工作可用性报告 · 最新稳定版复测

日期：2026-10-18。通过 NuGet 官方版本索引核实，当前最新稳定版为 0.0.6；已按用户更正升级依赖、锁文件并重新生成全部截图与断言结果。0.0.4 结论仅保留在 [历史记录](../0.0.4/SUI-Validation-Report.md)，不作为当前版本证据。测试对象：**nuget.org 发布的 SUI 0.0.6**，而非相邻 SUI 仓库中的未发布实现。

## 结论

**SUI 0.0.6 能支撑基础浅色 WPF 工作台的日常界面组合，但尚不能作为本设计书深色工作台的无障碍接入方案。** NuGet 安装、公共字典、输入与选择、命令禁用、数据绑定、虚拟化列表、表格、Tab、树和分隔布局均已在真实宿主中使用。发布包的 Tab 内容填充有可复现的组合问题；运行时主题覆盖是手册明确未提供的能力，属于宿主深色需求与库能力不匹配。

本轮交付的是可运行的 UI 验证场和证据，未实现串口工具。26 条宿主回归断言通过；这个数字不能替代 SUI 的视觉与能力验收。深色主题失败，设计书阶段 1 **未全部通过**。建议先解决主题资源覆盖及 Tab 容器默认布局，再发布新版包，由本宿主通过 NuGet 升级回归。

## 版本与接入证据

- 平台：Windows，.NET SDK 10.0.602，Desktop Runtime 10.0.13，目标 `net10.0-windows`。
- [项目引用](../../../src/SerialLink.App/SerialLink.App.csproj)、[锁文件](../../../src/SerialLink.App/packages.lock.json)：SUI 0.0.6，包哈希 `Xy3wA0w4qLL2JbjbiZiW0w5rlAjP/MSFWpB0eC+1rNRcnRzVubRipjG+EetucuO7vyGpjblMKOViQNpm38PLNg==`。
- 通过 `https://api.nuget.org/v3/index.json` 实际下载并还原；运行时加载输出目录中的 SUI.dll。没有 ProjectReference、HintPath 或手工复制库源码。
- 包内 nuspec 标记源码提交 `0a27be6f6292121a474d0779e60e876f5299c67c`，包含 net48、net8.0-windows7.0、net10.0-windows7.0 三个目标；本轮只运行验证 net10.0-windows，不能据此认定另两个目标已通过。本轮核对了包对应提交的相关样式。
- `App.xaml` 合并 `/SUI;component/SUIStyles.xaml`，包没有额外 NuGet 依赖。

## 工作场景结果

| 场景 | 实际使用 | 结果与证据 |
| --- | --- | --- |
| 安装与启动 | PackageReference、公共资源字典 | 通过；Release 构建零警告、零错误，真实窗口启动 |
| 摘要卡片 | SUICard 的 Title / Description / IconText | 基础展示通过；不能把它当任意内容面板，见 GAP-003 |
| 配置输入 | ComboBox 可编辑波特率、TextBox、CheckBox、SUI.Switch | 基础绑定与连接后禁用通过；自定义波特率拒绝非法值，硬件流控禁用 RTS |
| 发送表单 | 多行 TextBox、Primary Button、独立格式与行尾 | 通过；非法字符位置、奇数位错误、UTF-8 与 CRLF 字节断言 |
| 错误反馈 | 业务错误文本与命令 CanExecute | 宿主通过；没有将手写错误文本算作 SUI 自带验证组件能力 |
| 日志观测 | ListBox、滚动条、ContextMenu、ToolTip | 实际使用；过滤不改原集合及计数，暂停缓存与继续、清屏与清零分离 |
| 大列表 | Recycling + CanContentScroll | 10,000 条列表实际仅实现约 9 个可见项，滚动尾部仍小于 200；单轮加载约 1.45 秒。只能证明虚拟化有效，不能推出长期高吞吐性能合格 |
| 指令表 | DataGrid、CheckBoxColumn、TextColumn | 基础展示、行内编辑入口、列宽与横滚；集合复制/删除/排序通过宿主断言，完整编辑键盘路径待人工扩展 |
| Tab / 树 / 进度 | TabControl、TreeView、ProgressBar | 已集成；Tab 内容默认居中失败，通过显式 Stretch 适配后填充，见 GAP-002 |
| 分隔布局 | CustomGridSplitterStyle、SUI.GridSplitter.Horizontal | 0.0.4 已实际拖动两个方向；0.0.6 保留同一接入，人工拖拽待复查 |
| 最小窗口 | 1150×700 DIP、左栏独立滚动 | 主列表、右栏边界断言通过；图 08 确认可见，较低位置设置需滚动 |
| 深色主题 | 覆盖 SUI.Brush.Surface / Text | **失败**；DataGrid 保持白色 #FFFFFFFF，见 GAP-001 与图 06 |
| 快捷键与焦点 | Ctrl+F / Ctrl+Enter 已接入 | 未完成可靠的端到端键盘验收，不计通过 |
| DPI / 长时间稳定性 | 本机单环境 | 不足以判定；125%/150%/200% 多屏及长时间负载待测 |

## 主要问题与处理

1. **P1 · 深色主题能力缺口（非已承诺功能失效）**：样式内部静态引用并分别合并 Colors，宿主同名令牌覆盖不能更新已绑定画刷。应用层设置 Surface 为 #FF242832 后控件仍为 #FFFFFFFF。建议提供独立 Light/Dark 资源入口，并统一主题资源解析与可替换策略。没有在业务中复制/重写模板绕过。
2. **P1 · Tab 内容默认居中**：表格本身 VerticalAlignment 是 Stretch，但 Tab 的 `PART_SelectedContentHost` 被选项卡内容对齐设置为 Center，导致表格只有约 111 DIP 高。初步误认为 DataGrid 问题，检查真实视觉树后定位到 TabItem。显式设置两个方向 Stretch 并重新选择 Tab 后表格约 534 DIP 高。宿主 XAML 已应用该最小适配；建议库分离标题对齐与页面内容对齐，并补充填充型页面回归。
3. **P2 · 通用内容卡片缺口**：SUICard 当前是摘要控件。工作区使用原生 Border + SUI 令牌；建议另增可复用容器卡片，保留现有摘要 API。
4. **P2 · 可搜索选择与高级控件需进一步核验**：当前验证普通/可编辑 ComboBox，没有独立可搜索友好名称列表。Slider、对话框等候选能力未完成运行验证，不能从控件矩阵推定存在成熟 SUI 实现。

完整复现、预期/实际、截图、处理与回归状态见 [SUI-Gaps.md](SUI-Gaps.md)。

## 证据与复跑

运行 `pwsh -NoProfile -File scripts/Validate.ps1`。自动断言和能力观察保存在 [validation-results.json](screenshots/validation-results.json)。主题不支持作为明确的 observation 保留，不因宿主断言全通过而隐藏。

| 图 | 用途 |
| --- | --- |
| [01](screenshots/01-baseline.png) | 原始 SUI Tab 默认对齐复现，验证程序故意恢复 Center |
| [02](screenshots/02-invalid-hex.png) | 非法 HEX 错误反馈与发送禁用 |
| [03](screenshots/03-long-text.png) | 长文本显示与滚动 |
| [04](screenshots/04-10000-frames.png) | 万行日志滚动尾部 |
| [05](screenshots/05-minimum-window.png) | 未适配 Tab 的最小窗口 |
| [06](screenshots/06-theme-probe.png) | 应用层主题覆盖无效 |
| [07](screenshots/07-tab-layout-workaround.png) | Stretch 适配后工作区填充 |
| [08](screenshots/08-final-minimum-window.png) | 最终宿主最小窗口 |

图片来自真实 WPF Visual 渲染，不是 HTML 示意；不包含标题栏和 Popup。上一轮 0.0.4 曾用 Windows computer-use 检查实际窗口、连接后配置禁用与发送启用，以及两个方向的拖拽布局；本次 0.0.6 已重跑 WPF 窗口集成断言并检查更新后的渲染截图，未重新执行全部人工交互路径。没有把自动脚本直接调用命令等同于鼠标/键盘全路径验收。

## 本轮边界与后续优先级

Mock 可复现标准/空/长文本/万行场景，所有可见操作均有实现。Mock 连接接口与 ViewModel 分离；参数仅驱动演示状态，没有任何真实串口配置或通信。为了检验界面而实现的 HEX 转换和 UTF-8 发送均有断言；没有提前开发 CRC、Modbus、脚本或回放。

下一轮先处理 SUI-GAP-001/002 的库级资源与布局，按 SUI 规则同步手册和 Gallery，发布新 NuGet 版本后在宿主升级回归。之后补测完整键盘焦点链、表格编辑、弹出菜单、Tooltip、禁用/悬停/验证状态、DPI、多屏与持续日志性能。程序的配置持久化、定时发送、命令文件导入导出尚未实现，属于宿主待办，不应归咎 SUI。

本轮没有修改相邻 SUI 库，因此其手册、生成网页和 Gallery 无需同步变更；SerialLink 已按用户要求初始化独立的本地 Git 仓库并提交当前验证基线；没有推送或发布操作。




## 文档易用性验证缺项

本轮开发主要参考本地手册、Gallery 源码与 NuGet 包对应源码，未系统阅读在线说明书。尝试访问 NuGet 包网页未成功，包下载与版本查询通过官方接口完成。因此，在线说明书是否足以帮助普通使用者完成接入，尚未验证，不计作可用性通过项。

补充定性：核对 0.0.6 对应手册后，确认运行时明暗切换未被承诺；主题观察不能称为主题 API 故障。独立实验进一步确认组件本地字典、静态引用与画刷冻结的分别作用，见 [主题资源原因分析](Theme-Resource-Analysis.md)。
