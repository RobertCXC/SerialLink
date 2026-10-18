# SUI 缺口与问题状态 · 官方 NuGet 0.0.7

2026-10-18。以官方包的真实宿主回归为准；[总报告](SUI-Validation-Report.md)。

## SUI-GAP-002：Tab 内容默认居中——已解决

0.0.4/0.0.6 中，选中内容宿主最终为 Center，业务 Grid 和 DataGrid 虽为 Stretch 仍无法填充。历史约 111 DIP 的表格，在正常可用空间下应约 534 DIP。

0.0.7 官方包已通过独立缓存下载验证：无宿主本地对齐属性时默认填充，三页切换、窗口缩放、显式 Center 和清除 Center 后恢复默认全部通过。当前宿主不需要旧 Stretch 适配。

证据：[结果 JSON](screenshots/0.0.7/validation-results.json)、[默认布局](screenshots/0.0.7/07-tab-default-layout.png)。原始问题和旧适配代码见 [0.0.6 历史清单](history/0.0.6/SUI-Gaps.md)，不能再作为当前未解决问题。

## SUI-GAP-001：运行时主题资源覆盖——仍为能力边界

0.0.7 再次实测：Application.Resources 的 Surface 替换为 #FF242832，现有 DataGrid.Background 仍为 #FFFFFFFF，画刷对象未改变。

已核对的 0.0.6 手册明确未承诺运行时明暗切换 API；本轮没有将不支持的方式视为已有功能故障。它仍不能满足设计书深色工作台目标，但不是 Tab 修复的回归。

[本轮证据](screenshots/0.0.7/06-theme-probe.png) · [此前独立原因分析](Theme-Resource-Analysis.md)。后者的字典作用域、静态引用、冻结独立实验对应 0.0.6，不冒充 0.0.7 的完整机制复测。

## 其他项目

SUICard 通用内容容器、可搜索友好名称选择器属于之前登记的需求/候选能力，本轮没有新增完整 API 验收，不能推定已补齐或出现新缺陷。配置持久化、定时发送、导入导出属于宿主待办。

键盘、DataGrid 全编辑路径、Popup、焦点/悬停/禁用组合、多 DPI 和持续性能仍需补测。本轮只说明所覆盖的 33 条断言通过，不宣称 SUI 已无其他问题。
