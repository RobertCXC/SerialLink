# SerialLink：SUI 日常开发可用性验证

这里是 SUI 的真实业务场景验证宿主。串口只是界面题材；程序只使用模拟数据，不访问设备。当前结论与未通过项目见 [验证报告](docs/SUI-Validation-Report.md)。

## 启动

Windows + .NET 10 SDK（本机已验证 10.0.602 / Desktop Runtime 10.0.13）：

```powershell
dotnet restore SerialLink.sln --locked-mode
dotnet run --project src/SerialLink.App -c Release
```

也可直接启动 `src/SerialLink.App/bin/Release/net10.0-windows/SerialLink.App.exe`（需要 .NET 10 Desktop Runtime）。

```powershell
pwsh -NoProfile -File scripts/Validate.ps1 -Output docs/screenshots/0.0.7
```

验证脚本在真实 WPF 窗口中执行宿主断言，并输出 `docs/screenshots/0.0.7/validation-results.json` 和 PNG。已知 SUI 能力缺口单独记录，脚本返回成功不表示深色主题等缺口通过。PNG 是 WPF Visual 渲染，覆盖内容区域，不含标题栏与弹出层；人工窗口检查使用 Windows computer-use。

## 操作路径

1. 直接启动即可浏览标准帧；点击“打开模拟连接”后发送。配置项锁定，断开后恢复。
2. 输入非法 HEX，观察错误提示、预览与发送禁用；切换文本模式验证 UTF-8。
3. 搜索过滤、暂停/继续、清屏、独立清零计数；左栏向下滚动可选择空列表、长文本与万行场景，以及实时模拟接收和故障注入。
4. 在指令表双击编辑，新增/复制/调整顺序，发送所选；日志右键可复制 HEX 或加入指令表。
5. 拖动两个方向的分隔线；切换“帧详情”和“验收记录”。进度表示操作被触发，不代表通过验收。
6. “主题覆盖实验”复现 SUI-GAP-001；它不会切成完整深色主题。重新启动恢复基线。

导出当前过滤后的视图到 `%LOCALAPPDATA%/SerialLink.Validation/traffic.txt`，重复导出会覆盖此演示文件。日志只在内存中保留最近 10,000 帧；暂停缓存另有 10,000 帧上限，超限显示告警并增加错误数。没有完整日志落盘服务。

## 实现边界

- `PackageReference SUI 0.0.7` + `packages.lock.json`；没有本地 DLL 引用、ProjectReference 或复制 SUI 模板。
- `Services/ISerialSessionService`（位于 MockSerialSessionService.cs）：连接、模拟收发接口；ViewModel 不持有 SerialPort。
- `MainViewModel`：绑定、命令、过滤、显示缓存；`MainWindow`：纯视图行为（焦点、滚动、复制、表格提交）。
- `ValidationRunner`：STA/WPF 集成回归入口 `--verify <输出目录>`。
- 使用 SUI 的隐式控件样式及公开 Button、Switch、Splitter 样式键。业务面板用 WPF Border 组合主题令牌，原因见 SUI-GAP-003。
- 0.0.7 官方包已修复 Tab 默认填充；宿主不再设置显式 Stretch。包使用项目独立缓存 `artifacts/nuget-packages`，避免与本地预发布同版本包混用。

未实现真实串口、CRC/Modbus、脚本、定时发送、回放、配置持久化、命令文件导入导出。未提供原始参考图片，视觉按设计书文字规范验证。深色目标未通过，不能宣称完整阶段 1 验收完成。
