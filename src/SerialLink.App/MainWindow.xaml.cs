using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using SUI;
using SerialLink.App.Services;
using SerialLink.App.ViewModels;
using SerialLink.Core.Models;
using SerialLink.Core.Services;

namespace SerialLink.App;

public partial class MainWindow : Window
{
    private const int WmDeviceChange = 0x0219;

    private readonly bool verifyMode;
    private readonly DispatcherTimer hotplugDebounceTimer;
    private bool followTail = true, scrollQueued;

    public MainWindow()
    {
        InitializeComponent();
        verifyMode = Environment.GetCommandLineArgs().Contains("--verify");
        var vm = new MainViewModel(verifyMode ? new MockSerialSessionService() : new SerialSessionService());

        hotplugDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        hotplugDebounceTimer.Tick += (_, _) =>
        {
            hotplugDebounceTimer.Stop();
            vm.RefreshPorts(isHotplug: true);
        };

        if (!verifyMode)
        {
            vm.ExportPathRequested = () =>
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = "traffic.txt",
                    Filter = "日志文本 (*.txt)|*.txt|所有文件 (*.*)|*.*"
                };
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
            vm.ImportCommandsPathRequested = () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "指令表 JSON (*.json)|*.json|所有文件 (*.*)|*.*"
                };
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
            vm.ExportCommandsPathRequested = () =>
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = "commands.json",
                    Filter = "指令表 JSON (*.json)|*.json|所有文件 (*.*)|*.*"
                };
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
        }

        vm.ToastRequested += (message, title, severity) =>
        {
            var level = severity switch
            {
                "Success" => InfoSeverity.Success,
                "Warning" => InfoSeverity.Warning,
                "Error" => InfoSeverity.Error,
                _ => InfoSeverity.Info
            };
            ToastHost.Show(message, level, title);
        };

        vm.ErrorDialogRequested += (title, message) =>
            SUIDialog.Show(message, title, "确定", severity: InfoSeverity.Error, owner: this);

        vm.CopyTextRequested += text => CopyTextToClipboard(text);

        DataContext = vm;

        TrafficList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0 && e.VerticalChange != 0)
                followTail = e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 1;
        }));

        vm.Traffic.CollectionChanged += (_, e) =>
        {
            if (!followTail || scrollQueued) return;
            if (e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Reset)
            {
                scrollQueued = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    scrollQueued = false;
                    if (!followTail || TrafficList.Items.Count == 0) return;
                    var last = TrafficList.Items[TrafficList.Items.Count - 1];
                    TrafficList.ScrollIntoView(last);
                });
            }
        };

        vm.FocusSearchRequested += () => SearchBox.Focus();

        if (!verifyMode)
        {
            SourceInitialized += (_, _) =>
            {
                if (PresentationSource.FromVisual(this) is HwndSource source)
                    source.AddHook(WndProc);
            };
        }

        Closing += (_, _) => CommitCommandGridEdits();
        Closed += (_, _) =>
        {
            hotplugDebounceTimer.Stop();
            vm.Dispose();
        };

        var args = Environment.GetCommandLineArgs();
        if (args.Length > 2 && args[1] == "--verify")
            ContentRendered += async (_, _) => await ValidationRunner.Run(this, System.IO.Path.GetFullPath(args[2]));

        // Commit pending DataGrid edits before executing a toolbar action.
        PreviewMouseDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && !IsInsideGrid(d))
                CommitCommandGridEdits();
        };
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            hotplugDebounceTimer.Stop();
            hotplugDebounceTimer.Start();
        }
        return IntPtr.Zero;
    }

    private void CommitCommandGridEdits()
    {
        CommandGrid.CommitEdit();
        CommandGrid.CommitEdit(DataGridEditingUnit.Row, true);
    }

    private bool IsInsideGrid(DependencyObject d)
    {
        while (d != null)
        {
            if (d == CommandGrid) return true;
            d = d is Visual or Visual3D
                ? VisualTreeHelper.GetParent(d)
                : (d as FrameworkContentElement)?.Parent!;
        }
        return false;
    }

    private void CopyFrame_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { SelectedFrame: { } frame })
            CopyTextToClipboard(frame.Hex);
    }

    private void CopyTextToClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            ToastHost.Show("已复制 HEX 到剪贴板", InfoSeverity.Success, "剪贴板");
        }
        catch (COMException)
        {
            SUIDialog.Show("剪贴板正在被其他程序使用，请重试。", "剪贴板忙", "确定", severity: InfoSeverity.Warning, owner: this);
        }
    }
}
