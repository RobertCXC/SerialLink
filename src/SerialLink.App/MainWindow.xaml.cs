using System.Windows;
using SerialLink.App.Services;
using SerialLink.App.ViewModels;
namespace SerialLink.App;
public partial class MainWindow : Window
{
    private bool followTail = true, scrollQueued;
    public MainWindow()
    {
        InitializeComponent();
        var suiVersion = typeof(SUI.SUICard).Assembly.GetName().Version!.ToString(3);
        Title = $"Serial Link · SUI {suiVersion} 串口工具";
        SuiVersionLabel.Text = $"NuGet {suiVersion} / .NET 10";
        var verify = Environment.GetCommandLineArgs().Contains("--verify");
        var vm = new MainViewModel(verify ? new MockSerialSessionService() : new SerialSessionService());
        if (!verify) vm.ExportPathRequested = () => { var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "traffic.txt", Filter = "日志文本 (*.txt)|*.txt|所有文件 (*.*)|*.*" }; return dialog.ShowDialog(this) == true ? dialog.FileName : null; };
        DataContext = vm;
        TrafficList.AddHandler(System.Windows.Controls.ScrollViewer.ScrollChangedEvent, new System.Windows.Controls.ScrollChangedEventHandler((_, e) => { if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0 && e.VerticalChange != 0) followTail = e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 1; }));
        vm.Traffic.CollectionChanged += (_, _) => { if (followTail && !scrollQueued) { scrollQueued = true; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { scrollQueued = false; if (followTail && vm.Traffic.Count > 0) TrafficList.ScrollIntoView(vm.Traffic.Last()); })); } };
        vm.FocusSearchRequested += () => SearchBox.Focus();
        Closing += (_, _) => { CommandGrid.CommitEdit(); CommandGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true); };
        Closed += (_, _) => vm.Dispose();
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 2 && args[1] == "--verify") ContentRendered += async (_, _) => await ValidationRunner.Run(this, System.IO.Path.GetFullPath(args[2]));
        // Commit pending DataGrid edits before executing a toolbar action.
        PreviewMouseDown += (_, e) => { if (e.OriginalSource is System.Windows.DependencyObject d && !IsInsideGrid(d)) { CommandGrid.CommitEdit(); CommandGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true); } };
    }
    private bool IsInsideGrid(DependencyObject d) { while (d != null) { if (d == CommandGrid) return true; d = d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(d) : (d as FrameworkContentElement)?.Parent!; } return false; }
    private void CopyFrame_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { SelectedFrame: {} frame })
        { try { Clipboard.SetText(frame.Hex); } catch (System.Runtime.InteropServices.COMException) { MessageBox.Show("剪贴板正在被其他程序使用，请重试。"); } }
    }
}
