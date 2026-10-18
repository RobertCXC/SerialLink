# SerialLink 串口调试工具

SerialLink 使用 SUI 0.0.7 提供串口调试界面，默认运行访问真实串口。原来的 SUI 验收场景保留为独立测试入口。

## 启动

Windows + .NET 10 SDK / Desktop Runtime：

```powershell
dotnet restore SerialLink.sln --locked-mode
dotnet run --project src/SerialLink.App -c Release
```

也可启动 `src/SerialLink.App/bin/Release/net10.0-windows/SerialLink.App.exe`。

## 操作

1. 插入设备，点击刷新，选择 COM 端口。设置波特率、数据位、停止位、校验、流控及 DTR/RTS，再打开串口。连接期间锁定配置；RTS/CTS 接管 RTS。
2. 单次发送支持 HEX 或 UTF-8 文本，支持无行尾、CR、LF、CRLF。HEX 非法时显示位置和原因，禁止发送。Ctrl+Enter 发送，Enter 换行。
3. 实时接收默认开启。日志记录驱动每次读出的字节块，不代表完整协议帧。HEX 为原始字节；UTF-8 文本使用有状态解码器，跨读取块的字符会在后续字节到齐后显示。
4. 搜索同时匹配 HEX 和文本，Ctrl+F 聚焦搜索。可切换 HEX、时间戳及换行。暂停只暂停显示，接收与计数继续；继续后展示缓存。关闭“实时接收”则停止读取驱动，长期关闭可能导致驱动缓存溢出。
5. 清屏保留累计计数；验收记录中的清零计数保留日志。日志与暂停缓存分别保留最近 10,000 条，暂停缓存超限会告警并增加错误数。
6. 导出打开文件保存对话框，将当前过滤视图按时间、RX/TX、原始 HEX 保存为 UTF-8 文本。
7. 指令表支持编辑启用状态、名称和 HEX、新增、删除、复制、上下移动及发送所选。启用勾选决定所选指令是否允许发送，发送会应用当前行尾设置。日志右键可复制 HEX 或加入指令表；帧详情显示选中记录。
8. 正常关闭窗口时，串口配置、显示选项、发送内容和指令表保存到 `%LOCALAPPDATA%/SerialLink/settings.json`，下次启动恢复。不会自动重连。保存失败会提示。
9. 串口打开、读写失败时关闭连接并保留日志、增加错误数、显示原因。TX 记录表示驱动写入成功，不代表设备已确认收到；写超时可能已经发送部分字节，请检查设备后再重试。

## 保留的 SUI 验收工具

“加载场景”生成明确标注的测试数据，仅在断开连接时可用。它不来自真实设备，也不向设备发送。“测试断开连接”主动断开并记录测试错误。测试数据计入同一组显示计数；连接真实设备前可清屏和清零计数。

“主题覆盖实验”仍用于观察 SUI 颜色令牌覆盖行为，不是完整深色主题。验收记录只统计操作触发次数。原 SUI 缺口与历史结论见 [SUI 验证报告](docs/SUI-Validation-Report.md)，该报告描述模拟宿主阶段。

## 验证

```powershell
pwsh -NoProfile -File scripts/Validate.ps1 -Output artifacts/functional-validation
```

`--verify` 专用入口注入模拟串口，避免回归脚本访问设备或覆盖用户配置。脚本执行真实 WPF 窗口中的断言并输出 JSON 与 PNG。当前 37 项通过，覆盖参数传递、配置/指令恢复、真实模式空日志启动、发送字节和行尾、输入校验、搜索、暂停、缓存、指令操作与界面布局。

实际设备通信需要连接外部串口设备或成对虚拟串口验证，当前未完成硬件环回验收。未实现界面未提供的 CRC/Modbus、定时批量发送、脚本、回放、指令文件导入导出、完整日志落盘。

## 代码边界

- `Services/SerialSessionService.cs`：基于 System.IO.Ports 的真实串口枚举、配置、读写和释放；读取每 50ms 轮询，每次最多读取 5 × 64KiB。
- `Services/MockSerialSessionService.cs`：共享数据类型、输入解析、验收用模拟服务。
- `MainViewModel`：绑定、命令、过滤、计数、显示缓存、配置持久化。
- `MainWindow`：滚动、焦点、剪贴板、文件对话框及表格提交。
- `ValidationRunner`：STA/WPF 集成回归。

本批只修改 SerialLink，未修改 SUI 控件、资源或 Gallery。
