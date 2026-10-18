using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SerialLink.App.Services;
using SerialLink.App.ViewModels;

namespace SerialLink.App;

// 在真实 STA/WPF 窗口中执行；不使用截图推断逻辑，不访问真实串口。
internal static class ValidationRunner
{
    internal static async Task Run(MainWindow window, string output)
    {
        Directory.CreateDirectory(output);
        var results = new List<object>();
        var vm = (MainViewModel)window.DataContext;
        void Check(string name, bool pass, object? detail = null) { results.Add(new { name, pass, detail }); if (!pass) throw new InvalidOperationException(name); }
        void Observe(string name, object detail) => results.Add(new { name, observation = detail });
        async Task Layout() { await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle); }
        void Capture(string file)
        {
            var root = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual(); using (var dc = visual.RenderOpen()) { dc.DrawRectangle(window.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); } bitmap.Render(visual);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, file)); png.Save(stream);
        }
        try
        {
            var probe = new MockSerialSessionService();
            using (var configured = new MainViewModel(probe))
            {
                configured.BaudRate = "57600"; configured.DataBits = "7"; configured.StopBits = "2";
                configured.Parity = "Even"; configured.Handshake = "XON/XOFF"; configured.Dtr = true; configured.Rts = true;
                configured.ConnectCommand.Execute(null);
                Check("完整配置传入串口服务", probe.LastSettings is { BaudRate: 57600, DataBits: 7, StopBits: "2", Parity: "Even", Handshake: "XON/XOFF", Dtr: true, Rts: true });
            }
            var configPath = Path.Combine(output, "settings-test.json");
            using (var saved = new MainViewModel(new SerialSessionService(), configPath))
            {
                Check("真实模式启动无模拟日志", saved.Traffic.Count == 0 && saved.Streaming);
                saved.BaudRate = "38400"; saved.Commands.Clear(); saved.Commands.Add(new() { Name = "持久化测试", Data = "CA FE", Enabled = false });
                saved.SendMode = "文本"; saved.SendText = "配置恢复"; saved.Ending = "CRLF";
            }
            using (var restored = new MainViewModel(new SerialSessionService(), configPath))
            {
                Check("配置与指令表跨实例恢复", restored.BaudRate == "38400" && restored.Commands.Single() is { Name: "持久化测试", Data: "CA FE", Enabled: false } && restored.SendText == "配置恢复" && restored.SendMode == "文本" && restored.Ending == "CRLF");
            }
            var real = new SerialSessionService();
            real.Configure(new("", 115200, 8, "1", "None", "None", false, false));
            try { real.Connect(""); Check("空串口必须拒绝", false); } catch (InvalidOperationException) { Check("空串口拒绝且保持断开", !real.IsConnected); }
            await Layout();
            Check("NuGet 程序集加载", typeof(SUI.SUICard).Assembly.GetName().Name == "SUI", typeof(SUI.SUICard).Assembly.Location);
            Capture("01-baseline.png");
            Observe("DataGrid 默认布局", new { window.CommandGrid.VerticalAlignment, window.CommandGrid.ActualHeight });
            Check("未连接时发送禁用", !vm.SendCommand.CanExecute(null));
            vm.BaudRate = "bad"; vm.ConnectCommand.Execute(null); Check("非法波特率拒绝连接", vm.CanConfigure && vm.Status.Contains("正整数"));
            vm.BaudRate = "115200"; vm.ConnectCommand.Execute(null); Check("连接后锁定配置并启用发送", !vm.CanConfigure && vm.SendCommand.CanExecute(null));
            vm.SendText = "01 Z3"; Check("HEX 非法字符定位及发送禁用", vm.InputError.Contains("第 4") && !vm.SendCommand.CanExecute(null));
            await Layout(); Capture("02-invalid-hex.png");
            vm.SendText = "ABC"; Check("HEX 奇数位拒绝", vm.InputError.Contains("偶数"));
            vm.SendText = "01\n03 00\t00"; vm.Ending = "CRLF"; var before = vm.Traffic.Count; vm.SendCommand.Execute(null);
            Check("空白 HEX 与行尾保持正确字节", vm.Traffic.Count == before + 1 && vm.Traffic.Last().Hex == "01 03 00 00 0D 0A");
            vm.SendMode = "文本"; vm.SendText = "温度"; vm.Ending = "无"; vm.SendCommand.Execute(null); Check("UTF-8 文本发送", vm.Traffic.Last().Bytes.SequenceEqual(System.Text.Encoding.UTF8.GetBytes("温度")));
            var counts = vm.Counters; var total = vm.Traffic.Count; vm.Search = "温度"; Check("过滤不改变原始集合及计数", vm.TrafficView.Cast<object>().Count() == 1 && vm.Counters == counts && vm.Traffic.Count == total);
            vm.Search = ""; vm.PauseCommand.Execute(null); before = vm.Traffic.Count; vm.SendCommand.Execute(null); Check("暂停只缓存显示并继续计数", vm.Traffic.Count == before && vm.TrafficSummary.Contains("暂存 1"));
            vm.PauseCommand.Execute(null); Check("继续展示暂存帧", vm.Traffic.Count == before + 1);
            counts = vm.Counters; vm.ClearCommand.Execute(null); Check("清屏保留计数", vm.Traffic.Count == 0 && vm.Counters == counts);
            vm.Scenario = "长文本"; vm.LoadScenarioCommand.Execute(null); Check("长文本场景", vm.Traffic.Single().Text.Length > 1000); vm.HexDisplay = false; await Layout(); Capture("03-long-text.png"); vm.HexDisplay = true;
            vm.Scenario = "空列表"; vm.LoadScenarioCommand.Execute(null); Check("空状态可继续操作", vm.Traffic.Count == 0 && vm.SendCommand.CanExecute(null));
            vm.Scenario = "10,000 条日志"; var watch = Stopwatch.StartNew(); vm.LoadScenarioCommand.Execute(null); await Layout(); watch.Stop();
            Check("一万帧加载", vm.Traffic.Count == 10000);
            var realized = Enumerable.Range(0, window.TrafficList.Items.Count).Count(i => window.TrafficList.ItemContainerGenerator.ContainerFromIndex(i) != null);
            Check("SUI ListBox 实际虚拟化", realized > 0 && realized < 200, new { realized, loadMs = watch.ElapsedMilliseconds });
            window.TrafficList.ScrollIntoView(vm.Traffic.Last()); await Layout();
            Check("滚动到底部后仍虚拟化", Enumerable.Range(0, 10000).Count(i => window.TrafficList.ItemContainerGenerator.ContainerFromIndex(i) != null) < 200);
            Capture("04-10000-frames.png");
            vm.SelectedCommand = vm.Commands[0]; var n = vm.Commands.Count; vm.DuplicateCommand.Execute(null); Check("复制指令保持数据", vm.Commands.Count == n + 1 && vm.SelectedCommand!.Data == vm.Commands[0].Data);
            vm.MoveUpCommand.Execute(null); Check("指令顺序调整", vm.Commands.IndexOf(vm.SelectedCommand!) == n - 1); vm.RemoveCommand.Execute(null); Check("删除后选中项有效", vm.Commands.Count == n && vm.SelectedCommand != null);
            vm.Handshake = "RTS/CTS"; Check("流控接管 RTS", !vm.CanSetRts && !vm.Rts);
            vm.ExportCommand.Execute(null); Check("视图导出文件", File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SerialLink.Validation", "traffic.txt")));
            vm.FaultCommand.Execute(null); Check("故障禁用发送保留日志", !vm.SendCommand.CanExecute(null) && vm.Traffic.Count == 10000 && vm.Status.Contains("故障"));
            window.Width = 1150; window.Height = 700; await Layout(); Capture("05-minimum-window.png");
            var bounds = window.TrafficList.TransformToAncestor((Visual)window.Content).TransformBounds(new Rect(window.TrafficList.RenderSize));
            Check("最小窗口主日志仍可见", bounds.Width > 100 && bounds.Right <= ((FrameworkElement)window.Content).ActualWidth);
            window.Width = 1500; window.Height = 900; vm.Scenario = "标准帧 · 24 条"; vm.LoadScenarioCommand.Execute(null); await Layout();
            var surfaceBefore = window.CommandGrid.Background;
            vm.ThemeProbeCommand.Execute(null); await Layout();
            Observe("应用主题令牌覆盖实验", new { actual = window.CommandGrid.Background.ToString(), requested = "#FF242832", sameObject = ReferenceEquals(surfaceBefore, window.CommandGrid.Background), darkThemePass = window.CommandGrid.Background.ToString() == "#FF242832" }); Capture("06-theme-probe.png");
            var selectedHost = (ContentPresenter)window.CommandTabs.Template.FindName("PART_SelectedContentHost", window.CommandTabs);
            Check("Tab 默认填充无需宿主适配", selectedHost.HorizontalAlignment == HorizontalAlignment.Stretch && selectedHost.VerticalAlignment == VerticalAlignment.Stretch && window.CommandGrid.ActualHeight > 300, new { window.CommandGrid.ActualHeight, selectedHost.VerticalAlignment });
            var selectedTab = (TabItem)window.CommandTabs.Items[0];
            Check("Tab 无宿主对齐本地值", selectedTab.ReadLocalValue(Control.HorizontalContentAlignmentProperty) == DependencyProperty.UnsetValue && selectedTab.ReadLocalValue(Control.VerticalContentAlignmentProperty) == DependencyProperty.UnsetValue);
            for (int index = 0; index < window.CommandTabs.Items.Count; index++)
            {
                window.CommandTabs.SelectedIndex = index; await Layout();
                Check($"Tab {index + 1} 切页后默认填充", selectedHost.HorizontalAlignment == HorizontalAlignment.Stretch && selectedHost.VerticalAlignment == VerticalAlignment.Stretch);
            }
            window.CommandTabs.SelectedIndex = 0; await Layout();
            selectedTab.HorizontalContentAlignment = HorizontalAlignment.Center; selectedTab.VerticalContentAlignment = VerticalAlignment.Center;
            window.CommandTabs.SelectedIndex = 1; await Layout(); window.CommandTabs.SelectedIndex = 0; await Layout();
            Check("显式 Center 仍可生效", selectedHost.HorizontalAlignment == HorizontalAlignment.Center && selectedHost.VerticalAlignment == VerticalAlignment.Center);
            selectedTab.ClearValue(Control.HorizontalContentAlignmentProperty); selectedTab.ClearValue(Control.VerticalContentAlignmentProperty);
            window.CommandTabs.SelectedIndex = 1; await Layout(); window.CommandTabs.SelectedIndex = 0; await Layout();
            Check("清除显式对齐后恢复库默认填充", selectedHost.HorizontalAlignment == HorizontalAlignment.Stretch && selectedHost.VerticalAlignment == VerticalAlignment.Stretch && window.CommandGrid.ActualHeight > 300);
            Capture("07-tab-default-layout.png");
            window.Width = 1150; window.Height = 700; await Layout(); Capture("08-final-minimum-window.png");
            Check("最小窗口 Tab 默认仍填充", selectedHost.VerticalAlignment == VerticalAlignment.Stretch && window.CommandGrid.ActualHeight > 150);
            var commandBounds = window.CommandTabs.TransformToAncestor((Visual)window.Content).TransformBounds(new Rect(window.CommandTabs.RenderSize)); Check("最小窗口右栏未溢出", commandBounds.Right <= ((FrameworkElement)window.Content).ActualWidth + 1);
            foreach (var size in new[] { (Width: 1600, Height: 900), (Width: 1366, Height: 768) })
            {
                window.Width = size.Width; window.Height = size.Height; await Layout();
                Capture($"09-layout-{size.Width}x{size.Height}.png");
                var root = (FrameworkElement)window.Content;
                var logBounds = window.TrafficList.TransformToAncestor(root).TransformBounds(new Rect(window.TrafficList.RenderSize));
                var tableBounds = window.CommandGrid.TransformToAncestor(root).TransformBounds(new Rect(window.CommandGrid.RenderSize));
                Check($"{size.Width}×{size.Height} 日志与指令表可见且未溢出", logBounds.Width > 300 && logBounds.Height > 150 && tableBounds.Height > 150 && tableBounds.Right <= root.ActualWidth && tableBounds.Bottom <= root.ActualHeight);
            }
            window.WindowState = WindowState.Maximized; await Layout(); Capture("10-maximized.png");
            window.WindowState = WindowState.Normal; window.Width = 1600; window.Height = 900; await Layout();
        }
        catch (Exception ex) { results.Add(new { fatal = ex.ToString() }); Environment.ExitCode = 1; }
        finally { await File.WriteAllTextAsync(Path.Combine(output, "validation-results.json"), JsonSerializer.Serialize(new { date = DateTimeOffset.Now, framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, suiVersion = typeof(SUI.SUICard).Assembly.GetName().Version!.ToString(), results }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })); window.Close(); Application.Current.Shutdown(Environment.ExitCode); }
    }
}
