using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SUI;
using SerialLink.App.Services;
using SerialLink.App.ViewModels;
using SerialLink.Core.Models;
using SerialLink.Core.Services;

namespace SerialLink.App;

// 在真实 STA/WPF 窗口中执行；不使用截图推断逻辑，不访问真实串口。
internal static class ValidationRunner
{
    internal static async Task Run(MainWindow window, string output)
    {
        Directory.CreateDirectory(output);
        var results = new List<object>();
        var vm = (MainViewModel)window.DataContext;

        void Check(string name, bool pass, object? detail = null)
        {
            results.Add(new { name, pass, detail });
            if (!pass) throw new InvalidOperationException(name);
        }

        void Observe(string name, object detail) => results.Add(new { name, observation = detail });

        async Task Layout()
            => await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);

        void Capture(string file)
        {
            var root = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap(
                (int)Math.Ceiling(root.ActualWidth),
                (int)Math.Ceiling(root.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            var bgVisual = new DrawingVisual();
            using (var dc = bgVisual.RenderOpen())
            {
                dc.DrawRectangle(window.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            bitmap.Render(bgVisual);
            bitmap.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, file));
            png.Save(stream);
        }

        try
        {
            var probe = new MockSerialSessionService();
            using (var configured = new MainViewModel(probe))
            {
                configured.BaudRate = "57600";
                configured.DataBits = "7";
                configured.StopBits = "2";
                configured.Parity = "Even";
                configured.Handshake = "XON/XOFF";
                configured.Dtr = true;
                configured.Rts = true;
                configured.ConnectCommand.Execute(null);
                Check(
                    "完整配置传入串口服务",
                    probe.LastSettings is { BaudRate: 57600, DataBits: 7, StopBits: "2", Parity: "Even", Handshake: "XON/XOFF", Dtr: true, Rts: true });
            }

            var configPath = Path.Combine(output, "settings-test.json");
            if (File.Exists(configPath)) File.Delete(configPath);
            using (var saved = new MainViewModel(new SerialSessionService(), configPath))
            {
                Check("真实模式启动无模拟日志", saved.Traffic.Count == 0 && saved.Streaming);
                Check("新配置不预置发送内容和示例指令", saved.SendText == "" && saved.Commands.Count == 0);
                saved.BaudRate = "38400";
                saved.Commands.Clear();
                saved.Commands.Add(new CommandItem { Name = "持久化测试", Mode = "HEX", Data = "CA FE", Enabled = false, DelayMs = 250 });
                saved.SendMode = "文本";
                saved.SendText = "配置恢复";
                saved.Ending = "CRLF";
                saved.TextEncoding = "GBK";
                saved.PacketMode = PacketModes.IdleTimeout;
                saved.IdleTimeoutMs = 35;
            }
            using (var restored = new MainViewModel(new SerialSessionService(), configPath))
            {
                Check(
                    "配置与指令表跨实例恢复",
                    restored.BaudRate == "38400"
                    && restored.Commands.Single() is { Name: "持久化测试", Data: "CA FE", Enabled: false, DelayMs: 250 }
                    && restored.SendText == "配置恢复"
                    && restored.SendMode == "文本"
                    && restored.Ending == "CRLF"
                    && restored.TextEncoding == "GBK"
                    && restored.PacketMode == PacketModes.IdleTimeout
                    && restored.IdleTimeoutMs == 35);
            }

            var real = new SerialSessionService();
            real.Configure(new SerialSettings("", 115200, 8, "1", "None", "None", false, false));
            try
            {
                real.Connect("");
                Check("空串口必须拒绝", false);
            }
            catch (InvalidOperationException)
            {
                Check("空串口拒绝且保持断开", !real.IsConnected);
            }

            await Layout();
            Check("NuGet 程序集加载", typeof(SUICard).Assembly.GetName().Name == "SUI", AppContext.BaseDirectory);
            Check("SUI 0.9.0 PlaceholderText 挂载", !string.IsNullOrEmpty(TextBoxAssist.GetPlaceholderText(window.SearchBox)) && !string.IsNullOrEmpty(TextBoxAssist.GetPlaceholderText(window.SendBox)));
            Check("状态栏未连接 SUIBadge 为 Neutral", window.ConnectionBadge.Variant == BadgeVariant.Neutral);

            var rootElement = (FrameworkElement)window.Content;
            var resetBtnBounds = window.ResetCountersButton.TransformToAncestor(rootElement).TransformBounds(new Rect(window.ResetCountersButton.RenderSize));
            Check("状态栏清零按钮未溢出裁切", resetBtnBounds.Bottom <= rootElement.ActualHeight + 0.5 && resetBtnBounds.Right <= rootElement.ActualWidth + 0.5, new { resetBtnBounds.Bottom, rootElement.ActualHeight });

            Capture("01-baseline.png");
            Observe("DataGrid 默认布局", new { window.CommandGrid.VerticalAlignment, window.CommandGrid.ActualHeight });

            Check("未连接时发送禁用", !vm.SendCommand.CanExecute(null));
            vm.BaudRate = "bad";
            vm.ConnectCommand.Execute(null);
            Check("非法波特率拒绝连接并展示 SUIInfoBar", vm.CanConfigure && vm.Status.Contains("正整数") && window.AlertBanner.IsOpen);

            vm.BaudRate = "115200";
            vm.ConnectCommand.Execute(null);
            await Layout();
            Check("连接后锁定配置并启用发送", !vm.CanConfigure && vm.SendCommand.CanExecute(null) && window.ConnectionBadge.Variant == BadgeVariant.Success && !window.AlertBanner.IsOpen);

            vm.SendText = "01 Z3";
            Check("HEX 非法字符定位及发送禁用", vm.InputError.Contains("第 4") && !vm.SendCommand.CanExecute(null));
            await Layout();
            Capture("02-invalid-hex.png");

            vm.SendText = "ABC";
            Check("HEX 奇数位拒绝", vm.InputError.Contains("偶数"));

            vm.SendText = "01\n03 00\t00";
            vm.Ending = "CRLF";
            var before = vm.Traffic.Count;
            vm.SendCommand.Execute(null);
            Check("空白 HEX 与行尾保持正确字节", vm.Traffic.Count == before + 1 && vm.Traffic.Last().Hex == "01 03 00 00 0D 0A");

            vm.SendMode = "文本";
            vm.SendText = "温度";
            vm.Ending = "无";
            vm.SendCommand.Execute(null);
            Check("UTF-8 文本发送", vm.Traffic.Last().Bytes.SequenceEqual(System.Text.Encoding.UTF8.GetBytes("温度")));

            // 验证发送选中指令不覆盖单次发送区
            vm.SelectedCommand = vm.Commands[0];
            vm.SendSelectedCommand.Execute(null);
            Check("发送所选指令不覆盖单次发送框", vm.SendMode == "文本" && vm.SendText == "温度" && vm.Traffic.Last().Hex == "01 03 00 00 00 02");

            // 验证定时发送自动执行指定次数后停止
            vm.SendMode = "HEX";
            vm.SendText = "AA 55";
            vm.PeriodicIntervalMs = 20;
            vm.PeriodicTargetCount = 2;
            var beforePeriodic = vm.Traffic.Count;
            vm.PeriodicEnabled = true;
            await Task.Delay(220);
            await Layout();
            Check("定时发送按目标次数完成并停止", !vm.PeriodicEnabled && vm.PeriodicSentCount == 2 && vm.Traffic.Count == beforePeriodic + 2 && vm.Traffic.Last().Hex == "AA 55");

            // 验证 RX / TX 方向过滤 Pill
            vm.DirectionFilter = "TX";
            Check("方向 Pill 过滤仅显示 TX", vm.TrafficView.Cast<TrafficFrame>().All(f => f.Direction == "TX"));
            vm.DirectionFilter = "全部";

            var counts = vm.Counters;
            var total = vm.Traffic.Count;
            vm.Search = "温度";
            Check("过滤不改变原始集合及计数", vm.TrafficView.Cast<object>().Count() == 1 && vm.Counters == counts && vm.Traffic.Count == total);

            vm.Search = "";
            vm.PauseCommand.Execute(null);
            before = vm.Traffic.Count;
            vm.SendCommand.Execute(null);
            Check("暂停只缓存显示并继续计数", vm.Traffic.Count == before && vm.TrafficSummary.Contains("暂存 1"));
            vm.PauseCommand.Execute(null);
            Check("继续展示暂存帧", vm.Traffic.Count == before + 1);

            counts = vm.Counters;
            vm.ClearCommand.Execute(null);
            Check("清屏保留计数", vm.Traffic.Count == 0 && vm.Counters == counts);

            vm.Scenario = "长文本";
            vm.LoadScenarioCommand.Execute(null);
            Check("长文本场景", vm.Traffic.Single().Text.Length > 1000);
            vm.HexDisplay = false;
            vm.Wrap = true;
            await Layout();
            var trafficSv = FindDescendant<ScrollViewer>(window.TrafficList);
            Check("长文本换行禁用水平滚动条", trafficSv != null && trafficSv.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled && trafficSv.ExtentWidth <= trafficSv.ViewportWidth + 2, new { trafficSv?.ExtentWidth, trafficSv?.ViewportWidth });
            Capture("03-long-text.png");
            vm.HexDisplay = true;

            vm.Scenario = "空列表";
            vm.LoadScenarioCommand.Execute(null);
            Check("空状态可继续操作", vm.Traffic.Count == 0 && vm.SendCommand.CanExecute(null));

            vm.Scenario = "10,000 条日志";
            var watch = Stopwatch.StartNew();
            vm.LoadScenarioCommand.Execute(null);
            await Layout();
            watch.Stop();
            Check("一万帧加载", vm.Traffic.Count == 10000);
            var realized = Enumerable.Range(0, window.TrafficList.Items.Count).Count(i => window.TrafficList.ItemContainerGenerator.ContainerFromIndex(i) != null);
            Check("SUI ListBox 实际虚拟化", realized > 0 && realized < 200, new { realized, loadMs = watch.ElapsedMilliseconds });
            window.TrafficList.ScrollIntoView(vm.Traffic.Last());
            await Layout();
            Check("滚动到底部后仍虚拟化", Enumerable.Range(0, 10000).Count(i => window.TrafficList.ItemContainerGenerator.ContainerFromIndex(i) != null) < 200);
            Capture("04-10000-frames.png");

            vm.SelectedCommand = vm.Commands[0];
            var n = vm.Commands.Count;
            vm.DuplicateCommand.Execute(null);
            Check("复制指令保持数据", vm.Commands.Count == n + 1 && vm.SelectedCommand!.Data == vm.Commands[0].Data);
            vm.MoveUpCommand.Execute(null);
            Check("指令顺序调整", vm.Commands.IndexOf(vm.SelectedCommand!) == n - 1);
            vm.RemoveCommand.Execute(null);
            Check("删除后选中项有效", vm.Commands.Count == n && vm.SelectedCommand != null);

            // 验证指令 JSON 导入导出
            var cmdsPath = Path.Combine(output, "commands-test.json");
            vm.ExportCommandsPathRequested = () => cmdsPath;
            vm.ExportCommandsCommand.Execute(null);
            vm.Commands.Add(new CommandItem { Name = "临时指令", Data = "AA BB" });
            vm.ImportCommandsPathRequested = () => cmdsPath;
            vm.ImportCommandsCommand.Execute(null);
            Check("指令表 JSON 导出与导入恢复", vm.Commands.Count == n && File.Exists(cmdsPath));

            vm.Handshake = "RTS/CTS";
            Check("流控接管 RTS", !vm.CanSetRts && !vm.Rts);
            vm.ExportCommand.Execute(null);
            Check("视图导出文件", File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SerialLink.Validation", "traffic.txt")));

            vm.FaultCommand.Execute(null);
            await Layout();
            Check("故障禁用发送保留日志并显示 Danger 徽标", !vm.SendCommand.CanExecute(null) && vm.Traffic.Count == 10000 && vm.Status.Contains("故障") && window.ConnectionBadge.Variant == BadgeVariant.Danger && window.AlertBanner.IsOpen);
            Capture("06-alert-and-badge.png");
            vm.DismissAlertCommand.Execute(null);
            window.ToastHost.Clear();

            window.Width = 1150;
            window.Height = 700;
            await Layout();
            Capture("05-minimum-window.png");
            var bounds = window.TrafficList.TransformToAncestor(rootElement).TransformBounds(new Rect(window.TrafficList.RenderSize));
            Check("最小窗口主日志仍可见", bounds.Width > 100 && bounds.Right <= rootElement.ActualWidth);

            window.Width = 1500;
            window.Height = 900;
            vm.Scenario = "标准帧 · 24 条";
            vm.LoadScenarioCommand.Execute(null);
            await Layout();

            var selectedHost = (ContentPresenter)window.CommandTabs.Template.FindName("PART_SelectedContentHost", window.CommandTabs);
            Check("Tab 默认填充无需宿主适配", selectedHost.HorizontalAlignment == HorizontalAlignment.Stretch && selectedHost.VerticalAlignment == VerticalAlignment.Stretch && window.CommandGrid.ActualHeight > 300, new { window.CommandGrid.ActualHeight, selectedHost.VerticalAlignment });
            var selectedTab = (TabItem)window.CommandTabs.Items[0];
            Check("Tab 无宿主对齐本地值", selectedTab.ReadLocalValue(Control.HorizontalContentAlignmentProperty) == DependencyProperty.UnsetValue && selectedTab.ReadLocalValue(Control.VerticalContentAlignmentProperty) == DependencyProperty.UnsetValue);

            for (int index = 0; index < window.CommandTabs.Items.Count; index++)
            {
                window.CommandTabs.SelectedIndex = index;
                await Layout();
                Check($"Tab {index + 1} 切页后默认填充", selectedHost.HorizontalAlignment == HorizontalAlignment.Stretch && selectedHost.VerticalAlignment == VerticalAlignment.Stretch);
            }

            window.CommandTabs.SelectedIndex = 0;
            await Layout();
            selectedTab.HorizontalContentAlignment = HorizontalAlignment.Center;
            selectedTab.VerticalContentAlignment = VerticalAlignment.Center;
            window.CommandTabs.SelectedIndex = 1;
            await Layout();
            window.CommandTabs.SelectedIndex = 0;
            await Layout();
            Check("显式 Center 仍可生效", selectedHost.HorizontalAlignment == HorizontalAlignment.Center && selectedHost.VerticalAlignment == VerticalAlignment.Center);

            selectedTab.ClearValue(Control.HorizontalContentAlignmentProperty);
            selectedTab.ClearValue(Control.VerticalContentAlignmentProperty);
            window.CommandTabs.SelectedIndex = 1;
            await Layout();
            window.CommandTabs.SelectedIndex = 0;
            await Layout();
            Check("清除显式对齐后恢复库默认填充", selectedHost.HorizontalAlignment == HorizontalAlignment.Stretch && selectedHost.VerticalAlignment == VerticalAlignment.Stretch && window.CommandGrid.ActualHeight > 300);
            Capture("07-tab-default-layout.png");

            window.Width = 1150;
            window.Height = 700;
            await Layout();
            Capture("08-final-minimum-window.png");
            Check("最小窗口 Tab 默认仍填充", selectedHost.VerticalAlignment == VerticalAlignment.Stretch && window.CommandGrid.ActualHeight > 150);
            var commandBounds = window.CommandTabs.TransformToAncestor(rootElement).TransformBounds(new Rect(window.CommandTabs.RenderSize));
            Check("最小窗口右栏未溢出", commandBounds.Right <= rootElement.ActualWidth + 1);

            foreach (var size in new[] { (Width: 1600, Height: 900), (Width: 1366, Height: 768) })
            {
                window.Width = size.Width;
                window.Height = size.Height;
                await Layout();
                Capture($"09-layout-{size.Width}x{size.Height}.png");
                var logBounds = window.TrafficList.TransformToAncestor(rootElement).TransformBounds(new Rect(window.TrafficList.RenderSize));
                var tableBounds = window.CommandGrid.TransformToAncestor(rootElement).TransformBounds(new Rect(window.CommandGrid.RenderSize));
                Check($"{size.Width}×{size.Height} 日志与指令表可见且未溢出", logBounds.Width > 300 && logBounds.Height > 150 && tableBounds.Height > 150 && tableBounds.Right <= rootElement.ActualWidth && tableBounds.Bottom <= rootElement.ActualHeight);
            }

            window.WindowState = WindowState.Maximized;
            await Layout();
            Capture("10-maximized.png");
            window.WindowState = WindowState.Normal;
            window.Width = 1600;
            window.Height = 900;
            await Layout();
        }
        catch (Exception ex)
        {
            results.Add(new { fatal = ex.ToString() });
            Environment.ExitCode = 1;
        }
        finally
        {
            await File.WriteAllTextAsync(
                Path.Combine(output, "validation-results.json"),
                JsonSerializer.Serialize(
                    new
                    {
                        date = DateTimeOffset.Now,
                        framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                        suiVersion = typeof(SUICard).Assembly.GetName().Version!.ToString(),
                        results
                    },
                    new JsonSerializerOptions
                    {
                        WriteIndented = true,
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    }));
            window.Close();
            Application.Current.Shutdown(Environment.ExitCode);
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }
}
