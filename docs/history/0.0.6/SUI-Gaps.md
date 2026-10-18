# SUI 缺口与问题清单

测试版本统一为 NuGet SUI 0.0.6；优先级 P1 为影响目标场景，P2 为增强。以下是本地实测反馈，尚未向仓库或外部平台提交 Issue。

## SUI-GAP-001：应用层颜色覆盖不能实现深色主题

- 类型/严重度：宿主主题需求与库现有能力不匹配，P1（宿主目标优先级）；阻塞设计书深色工作台，**不属于已承诺主题切换 API 的功能缺陷**。包对应手册已说明没有运行时切换 API。
- 复现：启动 Demo → 点击右上“主题覆盖实验”。等效最小代码：

```csharp
Application.Current.Resources["SUI.Brush.Surface"] =
    new SolidColorBrush(Color.FromRgb(36, 40, 50));
```

- 预期：若库承诺可覆盖主题令牌，表面与配套文字颜色应采用宿主主题。
- 实际：DataGrid.Background 仍为 #FFFFFFFF，覆盖前后画刷对象相同；Text 等静态资源亦未形成完整深色切换。这说明当前替换方式不受支持，不说明任何主题实现方式都不可能。
- 证据：[图 06](screenshots/06-theme-probe.png)、JSON 的“应用主题令牌覆盖实验”。发布提交中样式使用 StaticResource，并在各样式字典分别合并 Colors。
- 临时处理：保留发布包浅色基线，不复制模板，不伪称完成深色设计。
- 建议：独立主题字典与明确加载顺序；让同一主题令牌从统一入口解析，按需采用 DynamicResource；覆盖 Popup、禁用、选中、验证与焦点态。
- 状态：**当前不支持，属于增强需求**；若后续新增该能力，新 NuGet 包需重新检查全部核心控件，不能只检查窗口背景。详见 [资源原因分析](Theme-Resource-Analysis.md)，包括启动前覆盖、新建控件、对象身份和冻结验证。

## SUI-GAP-002：TabItem 标题对齐影响页面内容填充

- 类型/严重度：布局组合体验问题，P1。
- 复现：合并 SUIStyles；TabControl 内放 TabItem，内容为 Grid（星号行）+ DataGrid + 底部按钮，外部容器填满窗口；不设置 TabItem 的内容对齐。
- 预期：数据工作区占满 Tab 内容区域，操作栏贴近底部。
- 实际：PART_SelectedContentHost 的 VerticalAlignment 为 Center，表格本身为 Stretch，但仅约 111 DIP 高；内容整体垂直居中。
- 证据：[原始图 01](screenshots/01-baseline.png)、[修正图 07](screenshots/07-tab-layout-workaround.png)、JSON 的布局祖先与适配高度观察。
- 最小宿主适配（已应用，不替换 SUI 样式）：

```xml
<TabItem Header="多条发送"
         HorizontalContentAlignment="Stretch"
         VerticalContentAlignment="Stretch">
    <!-- 正常业务布局 -->
</TabItem>
```

- 若在运行时修改已选中项，需重新选择该 Tab 才能观察完整布局刷新；自动验证中切走再切回。
- 建议：分离 Header 的居中对齐和页面内容的 Stretch；Gallery 增加带星号行、表格和固定底栏的填充型 Tab 示例。
- 回归：**宿主适配通过，发布库未修复**。约 534 DIP 表格高度与最小窗口边界断言通过。

## SUI-GAP-003：SUICard 不是通用内容容器

- 类型/严重度：API 能力缺口，P2；不是摘要卡片现有 API 的缺陷。
- 复现：将串口配置表单作为 Card 业务区域设计，核对 SUICard 公开属性及实际模板。
- 预期需求：标题/附加操作/任意内容的统一面板容器。
- 实际：公开 API 为 IconSource、Title、Description、IconText、IconColor，内部内容固定为摘要。不能把 UserControl.Content 的可赋值性当成受支持的业务内容插槽。
- 证据：[图 01 左上摘要卡片](screenshots/01-baseline.png)；宿主实际使用这三个摘要属性。
- 临时处理：摘要继续使用 SUICard，表单容器使用原生 Border，颜色、圆角采用 SUI 令牌，没有重写控件模板。
- 建议：新增独立容器型 Card（Header/Content/HeaderActions），保留摘要型卡片兼容性。
- 回归：**待库能力设计**；不算现有功能失败。

## SUI-GAP-004：可搜索端口选择体验未覆盖

- 类型/严重度：需求覆盖缺口，P2。
- 复现：模拟端口列表使用标准 ComboBox，波特率使用 IsEditable ComboBox。
- 实际：基础下拉与编辑可用；本轮没有实现按友好名称包含匹配、空结果提示或大列表搜索体验。
- 预期需求：友好名称搜索并保留选中值，支持键盘选择和无结果状态。
- 临时处理：用普通下拉展示两个模拟端口，未声称完成“可搜索端口”。
- 建议：先明确原生 ComboBox 可满足的搜索边界，再决定是否新增通用筛选选择控件。
- 回归：**待验证/设计**；不能据此认定发布包已有的 ComboBox 损坏。

## 候选能力与宿主待办（不计库缺陷）

- Slider、对话框、文件选择、TimePicker 等未做运行验收；未使用时不得宣称通过或缺失。
- Ctrl+F / Ctrl+Enter 已配置，但端到端键盘验收不足；表格编辑全过程、Tooltip 与 ContextMenu 的完整可达性同样待补测。
- 配置持久化、定时发送、命令导入导出不属于当前已经验证的 SUI 能力。
- 一万帧同步场景加载约 1.45 秒，属于宿主数据准备与绑定整体开销；尚未分离库耗时，不能归因 SUI 性能缺陷。后续用异步准备、分批提交、内存和帧率测量补测。
- 设计书保留了原 .NET 8、串口 MVP 等旧段落；本轮按其第零章最高优先级解释：.NET 10 / NuGet / Mock / UI 验证。没有把旧的串口交付目标作为本轮目标。
