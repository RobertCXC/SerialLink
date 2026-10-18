# UI 验收记录 · SUI 0.0.7 官方包

2026-10-18，Windows / .NET 10。当前依赖来自 nuget.org 独立缓存下载，非本地预发布同版本包。

- [x] PackageReference 与正式包哈希锁定，独立缓存避免本地同版本污染。
- [x] Release 零警告零错误，33 条真实 WPF 宿主断言通过。
- [x] 三个 Tab 没有显式 Stretch；默认内容填充正常。
- [x] Tab 切换、最小窗口、显式 Center、清除本地值恢复默认。
- [x] 输入错误、模拟连接与发送、故障、过滤、暂停、清屏与计数、指令集合和导出原有检查通过。
- [x] 10,000 帧列表容器虚拟化与尾部滚动。
- [ ] 深色目标：应用层替换资源仍不能实现主题切换，属于能力边界。
- [ ] 全部键盘链、表格编辑路径、Popup 与状态组合矩阵。
- [ ] 本轮 Windows 人工拖拽复验、多 DPI、多屏与持续负载。

[结果](screenshots/0.0.7/validation-results.json) · [报告](SUI-Validation-Report.md) · [问题状态](SUI-Gaps.md)

测试程序仅在“显式 Center 仍受支持”的检查期间设置 Center，随后 ClearValue 恢复默认；没有给业务 Tab 重新应用 Stretch。当前截图证明的是包默认行为。正常运行与验证运行均使用相同 NuGet DLL。

整体阶段 1 仍未完全通过（深色与完整交互尚有边界），但 Tab 缺陷的公开包验收已经通过。
