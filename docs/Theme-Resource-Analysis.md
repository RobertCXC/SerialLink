# SUI 0.0.6 主题资源原因分析

本次直接引用 NuGet SUI [0.0.6]，在独立 STA/WPF 程序中加载公共字典，读取实际对象引用和依赖属性；没有修改 SUI 或 SerialLink 界面代码。

## 定性修正

包对应提交的 `doc/使用手册.md`“主题令牌”已明确说明：调整库配色需要修改 Colors.xaml 并重新构建；当前没有运行时明暗主题切换 API。因此之前的 GAP-001 应理解为**深色/可替换主题能力不满足宿主需求**，不能理解为已承诺的主题切换功能出错。修改库源码重建也不等同于在宿主通过原发布 NuGet 包直接配置主题。

## 三个机制

1. **字典作用域**：SUIStyles.xaml 合并 Colors，同时 DataGridStyles.xaml 等组件字典也分别合并 Colors。DataGrid 样式取到组件字典里的 Surface，而不是宿主 Application.Resources 同名项。实测 DataGrid.Background 与组件字典 Surface 是同一对象，与聚合字典 Surface 不是同一对象。
2. **静态引用**：样式 Setter 使用 StaticResource，解析后保留画刷对象，运行时把应用字典同名项替换成另一个画刷，不会建立重新查找关系。复用原样式创建新 DataGrid 也仍使用旧画刷。
3. **画刷冻结**：Colors.xaml 使用 po:Freeze=True。实测内部 Surface.IsFrozen 为 true，直接修改其 Color 抛出 InvalidOperationException。冻结不是替换字典项无效的原因，但阻止了原地修改共享画刷这一条路径。

## 最小实验结果

| 实验 | 应用层 Surface | DataGrid.Background |
| --- | --- | --- |
| 加载 SUI 后替换应用资源 | #FF242832 | #FFFFFFFF |
| 应用资源先设深色，再加载 SUI | #FF242832 | #FFFFFFFF |
| 替换后新建 DataGrid，复用 SUI 样式 | #FF242832 | #FFFFFFFF |
| 单独对 DataGrid.Background 调用 SetResourceReference | #FF242832 | #FF242832 |

两组原始结果：[加载后替换](screenshots/theme-probe-after-load.json)、[加载前配置](screenshots/theme-probe-before-load.json)。

动态引用对照：

```csharp
grid.SetResourceReference(Control.BackgroundProperty, "SUI.Brush.Surface");
```

它只证明该属性可以动态读取应用资源，并非完整主题修复。DataGrid 表头、行、单元格、悬停/选中/禁用、文字等分别存在静态资源引用，不能只改最外层 Background 就宣称支持深色。

## 如果要支持宿主主题配置

先明确是否要支持“启动前指定固定配色”与“运行时主题切换”，两者是不同要求。面向消费者 NuGet 配色和运行时切换，通常需要统一的默认/主题资源入口、明确宿主覆盖顺序，以及需要换肤的颜色属性采用动态资源解析；布局数值、几何等无需全部改成 DynamicResource。Popup、自定义控件与模板内部也要一起验收。

如果库继续定位为固定配色样式库，当前机制符合其文档边界；宿主深色需求只能登记为增强请求，不应当作功能回归缺陷。

参考：[WPF 资源机制](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/systems/xaml-resources-overview)、[合并资源字典](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/systems/xaml-resources-merged-dictionaries)。
