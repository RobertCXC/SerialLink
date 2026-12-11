# SerialLink 串口调试助手

SerialLink 是一款轻量、简洁、即开即用的 Windows 桌面串口调试工具，适合单片机调试、嵌入式开发与工控设备联调。界面清爽直观，支持串口热插拔、多编码收发、定时发送与多条指令队列管理。

## 下载与运行

1. 前往本仓库的 [Releases 页面](https://github.com/RobertCXC/SerialLink/releases) 下载最新版本的 Windows 64 位单文件程序（`SerialLink-<版本号>-win-x64.exe`）。
2. 运行环境要求：Windows 10 / 11（64 位），系统需已安装 **.NET 10 Desktop Runtime (x64)**。
   - 若双击运行时提示缺少运行环境，可按提示从微软官网下载安装 `.NET Desktop Runtime 10.0 (x64)`，安装后即可直接运行，无需解压或额外配置文件。

## 主要功能

- **串口配置与热插拔**
  - 自动识别串口设备并显示友好名称（如 `COM3 · USB-SERIAL CH340`），插入或拔出 USB 转串口设备时自动刷新列表。
  - 支持标准及自定义波特率、数据位（5–8）、停止位（1 / 1.5 / 2）、校验位（None / Odd / Even / Mark / Space）、流控（None / RTS/CTS / XON/XOFF）与 DTR/RTS 控制（开启 RTS/CTS 流控时自动接管 RTS）。
  - 连接期间锁定串口参数，底部状态徽标实时显示“未连接 / 已连接 / 异常断开”。
- **接收监视与分包解码**
  - 支持 **HEX 显示**、**时间戳**、**自动换行** 与 **实时接收开关**。
  - 支持 **UTF-8 / GBK / ASCII** 文本编码，跨包到达的多字节中文字符可正确拼接解码，不会出现半个字符乱码。
  - 提供三种分包方式：**原始块**（驱动每次读取直接显示）、**空闲超时**（可调 5–5000 ms，适合按时间间隔合并一帧）与 **换行符**（按 `\n` 断帧）。
  - 支持按方向（全部 / RX / TX）和关键字即时搜索过滤（`Ctrl+F`），支持暂停界面显示（后台继续接收并累计字节计数）、清屏、右键复制 HEX 及将当前视图导出为文本文件。
- **单次与定时发送**
  - 支持 **HEX**（自动忽略空格与换行，输入非法字符时实时标红并定位错误位置）与 **文本** 发送，支持 `无 / CR / LF / CRLF` 行尾。
  - 快捷键：`Ctrl+Enter` 立即发送，`Enter` 输入换行，发送前可预览最终字节序列。
  - 支持 **定时发送**：可自定义发送间隔（ms）与发送次数（`0` 为无限循环），并可随时停止。
- **多条指令表与帧详情**
  - 右侧“多条发送”表格支持行内直接编辑启用勾选、名称、模式（HEX / 文本）、内容、延时（ms），每行提供快捷“发”按钮，支持新增、删除、复制、上移、下移、顺序/循环批量发送以及 JSON 指令表导入导出。
  - “帧详情”页展示选中帧的方向、字节数、时间戳、原始 HEX 及按当前编码解码的文本内容，方便核对长帧数据。
- **自动记忆配置**
  - 正常关闭软件时，串口参数、接收设置、定时配置、发送内容和指令表会自动保存在本机 `%LOCALAPPDATA%\SerialLink\settings.json`，下次打开自动恢复（不会擅自自动连接串口，避免误触发外设）。

## 快捷键一览

| 快捷键 | 功能 |
| --- | --- |
| `Ctrl + Enter` | 发送当前“单次发送”区内容 |
| `Ctrl + F` | 聚焦接收监视器搜索框 |

---

## 关于界面库：SUI

SerialLink 的全部界面由 **[SUI](https://github.com/RobertCXC/SUI)** 构建。

> **SUI — Small UI. Sharp Experience.**
>
> 一套面向 Windows 桌面应用的轻量、原生、可组合 WPF UI 基础组件库（支持 `.NET Framework 4.8` / `.NET 8` / `.NET 10`）。

- **设计理念**：坚持 WPF 原生控件、依赖属性与资源字典体系，不强行接管应用路由或业务架构；通过克制的留白、圆角、色彩层次与流畅动效打造干净耐看的桌面工具体验。
- **项目资源**：
  - GitHub 源码：[https://github.com/RobertCXC/SUI](https://github.com/RobertCXC/SUI)
  - NuGet 包：[https://www.nuget.org/packages/SUI](https://www.nuget.org/packages/SUI)
  - 在线使用手册：[https://robertcxc.github.io/SUI/](https://robertcxc.github.io/SUI/)

如果你也在开发轻量级 WPF 桌面工具，欢迎了解和试用 SUI。

---

## 从源码构建（开发者）

```powershell
# 还原并运行单元测试
dotnet test SerialLink.sln -c Release

# 运行界面程序
dotnet run --project src/SerialLink.App -c Release

# 发布 Windows 64 位单文件（依赖系统 .NET 10 Desktop Runtime）
dotnet publish src/SerialLink.App/SerialLink.App.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false
```

更多工程验收报告与 SUI 组件验证记录见 [docs/SUI-Validation-Report.md](docs/SUI-Validation-Report.md) 与 [docs/SUI-Gaps.md](docs/SUI-Gaps.md)。
