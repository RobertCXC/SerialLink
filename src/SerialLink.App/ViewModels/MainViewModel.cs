using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using SerialLink.App.Services;

namespace SerialLink.App.ViewModels;

public sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) { if (CanExecute(parameter)) execute(); }
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
public sealed class CommandItem
{
    public bool Enabled { get; set; } = true;
    public string Name { get; set; } = "新指令";
    public string Data { get; set; } = "01 03 00 00 00 02";
}
public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ISerialSessionService service;
    private readonly string settingsPath;
    private readonly DispatcherTimer timer;
    private readonly HashSet<string> actions = ["接入"];
    private readonly List<RelayCommand> relayCommands = [];
    private readonly Queue<TrafficFrame> pending = new();
    private long rx, tx;
    private int errors;
    private bool connected, paused, streaming, hexDisplay = true, showTimestamp = true, wrap = true, dtr, rts;
    private string search = "", sendText = "01 03 00 00 00 02", sendMode = "HEX", ending = "无", status = "就绪 · 请选择串口", baudRate = "115200", handshake = "None";
    private string port = "", scenario = "标准帧 · 24 条";
    public MainViewModel(ISerialSessionService session, string? configurationPath = null)
    {
        service = session;
        settingsPath = configurationPath ?? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SerialLink", "settings.json");
        Ports = new(service.GetPorts()); Port = Ports.FirstOrDefault() ?? "";
        TrafficView = CollectionViewSource.GetDefaultView(Traffic);
        TrafficView.Filter = o => o is TrafficFrame f && (string.IsNullOrWhiteSpace(Search) || f.Hex.Contains(Search, StringComparison.OrdinalIgnoreCase) || f.Text.Contains(Search, StringComparison.OrdinalIgnoreCase));
        ConnectCommand = Make(ToggleConnection);
        RefreshCommand = Make(() => { var selected = Port; try { var available = service.GetPorts(); Ports.Clear(); foreach (var p in available) Ports.Add(p); Port = Ports.Contains(selected) ? selected : Ports.FirstOrDefault() ?? ""; } catch (Exception ex) { Status = $"刷新失败：{ex.Message}"; return; } Mark("连接", "已刷新串口列表"); });
        SendCommand = Make(Send, () => connected && InputError.Length == 0);
        PauseCommand = Make(() => { Paused = !Paused; if (!Paused) { foreach (var f in pending) AddVisible(f); pending.Clear(); } Changed(nameof(TrafficSummary)); Mark("暂停", Paused ? "已暂停显示，接收计数继续" : "已恢复显示"); });
        ClearCommand = Make(() => { Traffic.Clear(); pending.Clear(); SelectedFrame = null; Changed(nameof(TrafficSummary)); Mark("清屏", "显示已清空，字节计数保留"); });
        ResetCountersCommand = Make(() => { rx = tx = errors = 0; Changed(nameof(Counters)); Status = "计数已清零，显示保留"; });
        LoadScenarioCommand = Make(LoadScenario, () => service is MockSerialSessionService || !connected);
        FaultCommand = Make(() => { Disconnect(); errors++; Changed(nameof(Counters)); Mark("故障", "测试断开：连接已关闭，发送禁用，日志保留（故障注入）"); });
        ThemeProbeCommand = Make(() => { Application.Current.Resources["SUI.Brush.Surface"] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(36, 40, 50)); Application.Current.Resources["SUI.Brush.Text"] = System.Windows.Media.Brushes.White; Mark("主题", "已覆盖应用颜色令牌；观察控件是否仍为浅色（SUI-GAP-001）"); });
        ExportCommand = Make(() => { try { var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SerialLink.Validation"); System.IO.Directory.CreateDirectory(dir); var path = ExportPathRequested != null ? ExportPathRequested() : System.IO.Path.Combine(dir, "traffic.txt"); if (path == null) return; System.IO.File.WriteAllLines(path, TrafficView.Cast<TrafficFrame>().Select(f => $"{f.Timestamp:O}\t{f.Direction}\t{f.Hex}")); Mark("导出", $"已导出当前视图：{path}"); } catch (Exception ex) { Status = $"导出失败：{ex.Message}"; } });
        AddCommand = Make(() => { var c = new CommandItem { Name = $"指令 {Commands.Count + 1}" }; Commands.Add(c); SelectedCommand = c; Status = "已新增，可双击单元格编辑"; });
        RemoveCommand = Make(() => { if (SelectedCommand is {} c) { var i = Commands.IndexOf(c); Commands.Remove(c); SelectedCommand = Commands.ElementAtOrDefault(Math.Min(i, Commands.Count - 1)); Status = "已删除指令"; } }, () => SelectedCommand != null);
        DuplicateCommand = Make(() => { if (SelectedCommand is {} c) { var copy = new CommandItem { Name = c.Name + " 副本", Data = c.Data, Enabled = c.Enabled }; Commands.Add(copy); SelectedCommand = copy; } }, () => SelectedCommand != null);
        MoveUpCommand = Make(() => Move(-1), () => SelectedCommand != null && Commands.IndexOf(SelectedCommand) > 0);
        MoveDownCommand = Make(() => Move(1), () => SelectedCommand != null && Commands.IndexOf(SelectedCommand) < Commands.Count - 1);
        SendSelectedCommand = Make(() => { if (SelectedCommand is {} c) { if (!c.Enabled) { Status = "该指令未启用"; return; } SendMode = "HEX"; SendText = c.Data; Send(); } }, () => connected && SelectedCommand != null);
        AddFrameCommand = Make(() => { if (SelectedFrame is {} f) { var c = new CommandItem { Name = "来自选中帧", Data = f.Hex }; Commands.Add(c); SelectedCommand = c; Status = "选中帧已加入指令表"; } }, () => SelectedFrame != null);
        FocusSearchCommand = Make(() => FocusSearchRequested?.Invoke());
        Commands.Add(new() { Name = "读取温度" }); Commands.Add(new() { Name = "设置阈值", Data = "01 06 00 01 00 19" }); SelectedCommand = Commands[0];
        timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) => { if (connected && Streaming) { try { for (var i = 0; i < 5; i++) { var frame = service.Receive(); if (frame == null) break; Accept(frame); } } catch (Exception ex) { HandleDeviceError(ex); } } };
        timer.Start(); if (service is MockSerialSessionService) LoadScenario(); else { streaming = true; RestoreSettings(); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? FocusSearchRequested;
    public Func<string?>? ExportPathRequested { get; set; }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Changed(name); return true; }
    private RelayCommand Make(Action run, Func<bool>? can = null) { var c = new RelayCommand(run, can); relayCommands.Add(c); return c; }
    private void RefreshCommands() { foreach (var c in relayCommands) c.Refresh(); }
    private void Mark(string key, string message) { actions.Add(key); Status = message; Changed(nameof(Coverage)); Changed(nameof(CoverageText)); }
    public string Status { get => status; private set => Set(ref status, value); }
    public int Coverage => actions.Count;
    public string CoverageText => $"已触发 {Coverage}/10 种操作";
    public string Counters => $"RX {rx:N0} B  |  TX {tx:N0} B  |  错误 {errors}  |  UTF-8";
    public string TrafficSummary => $"显示 {(TrafficView as CollectionView)?.Count:N0} / {Traffic.Count:N0} 帧 · 暂存 {pending.Count:N0} · {(Paused ? "已暂停显示" : "实时视图")}";
    public string ConnectionAction => connected ? "断开连接" : "打开串口";
    public bool CanConfigure => !connected;
    public string PauseAction => Paused ? "继续" : "暂停";
    public bool Paused { get => paused; private set { Set(ref paused, value); Changed(nameof(PauseAction)); } }
    public bool Streaming { get => streaming; set { Set(ref streaming, value); Status = value ? "实时接收已启用（连接后生效）" : "实时读取已关闭，驱动缓存有限；如需持续接收请使用“暂停”暂停显示"; } }
    public bool HexDisplay { get => hexDisplay; set => Set(ref hexDisplay, value); }
    public bool ShowTimestamp { get => showTimestamp; set => Set(ref showTimestamp, value); }
    public bool Wrap { get => wrap; set => Set(ref wrap, value); }
    public bool Dtr { get => dtr; set => Set(ref dtr, value); }
    public bool Rts { get => rts; set => Set(ref rts, value); }
    public string Handshake { get => handshake; set { Set(ref handshake, value); if (!CanSetRts) Rts = false; Changed(nameof(CanSetRts)); } }
    public bool CanSetRts => Handshake != "RTS/CTS";
    public string BaudRate { get => baudRate; set => Set(ref baudRate, value); }
    public string Port { get => port; set => Set(ref port, value); }
    public string Scenario { get => scenario; set => Set(ref scenario, value); }
    public string DataBits { get; set; } = "8";
    public string StopBits { get; set; } = "1";
    public string Parity { get; set; } = "None";
    public string[] BaudRates { get; } = ["9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600"];
    public string[] DataBitsOptions { get; } = ["5", "6", "7", "8"];
    public string[] StopBitsOptions { get; } = ["1", "1.5", "2"];
    public string[] Parities { get; } = ["None", "Odd", "Even", "Mark", "Space"];
    public string[] Handshakes { get; } = ["None", "RTS/CTS", "XON/XOFF"];
    public string[] Scenarios { get; } = ["标准帧 · 24 条", "空列表", "长文本", "10,000 条日志"];
    public string[] SendModes { get; } = ["HEX", "文本"];
    public string[] Endings { get; } = ["无", "CR", "LF", "CRLF"];
    public ObservableCollection<string> Ports { get; }
    public ObservableCollection<TrafficFrame> Traffic { get; } = [];
    public ICollectionView TrafficView { get; }
    public ObservableCollection<CommandItem> Commands { get; } = [];
    private CommandItem? selectedCommand;
    public CommandItem? SelectedCommand { get => selectedCommand; set { Set(ref selectedCommand, value); RefreshCommands(); } }
    private TrafficFrame? selectedFrame; public TrafficFrame? SelectedFrame { get => selectedFrame; set { Set(ref selectedFrame, value); RefreshCommands(); } }
    public string Search { get => search; set { Set(ref search, value); TrafficView.Refresh(); Changed(nameof(TrafficSummary)); Mark("搜索", $"当前过滤：{(string.IsNullOrEmpty(value) ? "全部" : value)}"); } }
    public string SendText { get => sendText; set { Set(ref sendText, value); InputChanged(); } }
    public string SendMode { get => sendMode; set { Set(ref sendMode, value); InputChanged(); } }
    public string Ending { get => ending; set { Set(ref ending, value); InputChanged(); } }
    public string InputError { get { try { Payload.Parse(SendText, SendMode, Ending); return ""; } catch (FormatException ex) { return ex.Message; } } }
    public string Preview { get { try { return "发送预览  " + BitConverter.ToString(Payload.Parse(SendText, SendMode, Ending)).Replace('-', ' '); } catch (FormatException) { return "HEX 无效，已禁用发送"; } } }
    private void InputChanged() { Changed(nameof(InputError)); Changed(nameof(Preview)); RefreshCommands(); }
    private void ToggleConnection()
    {
        if (connected) { Disconnect(); Mark("连接", "串口连接已关闭"); return; }
        if (!int.TryParse(BaudRate, out var baud) || baud <= 0) { Status = "波特率必须为正整数"; return; }
        try { service.Configure(new(Port, baud, int.Parse(DataBits), StopBits, Parity, Handshake, Dtr, Rts)); service.Connect(Port); connected = true; ConnectionChanged(); Mark("连接", $"已连接 {Port} · {BaudRate}, {DataBits}, {Parity}, {StopBits}"); }
        catch (Exception ex) { HandleDeviceError(ex); }
    }
    private void Disconnect() { try { service.Disconnect(); } finally { connected = false; ConnectionChanged(); } }
    private void HandleDeviceError(Exception ex) { try { Disconnect(); } catch { } errors++; Changed(nameof(Counters)); Status = $"串口操作失败：{ex.Message}"; }
    private void ConnectionChanged() { Changed(nameof(ConnectionAction)); Changed(nameof(CanConfigure)); RefreshCommands(); }
    private void Send()
    {
        if (!connected) { Status = "请先打开串口"; return; }
        try { Accept(service.Send(Payload.Parse(SendText, SendMode, Ending))); Mark("发送", "TX 已发送"); }
        catch (FormatException ex) { Status = ex.Message; }
        catch (Exception ex) { HandleDeviceError(ex); }
    }
    private void Move(int delta) { if (SelectedCommand is {} c) { var index = Commands.IndexOf(c); var target = index + delta; if (target >= 0 && target < Commands.Count) Commands.Move(index, target); RefreshCommands(); } }
    private void AddVisible(TrafficFrame f) { Traffic.Add(f); if (Traffic.Count > 10000) Traffic.RemoveAt(0); }
    private void Accept(TrafficFrame f)
    {
        if (f.Direction == "RX") rx += f.Bytes.Length; else tx += f.Bytes.Length;
        if (Paused) { if (pending.Count == 10000) { pending.Dequeue(); errors++; Status = "暂停缓存已满：最旧展示帧被丢弃（计数保留）"; } pending.Enqueue(f); } else AddVisible(f);
        Changed(nameof(Counters)); Changed(nameof(TrafficSummary));
    }
    private void LoadScenario()
    {
        Traffic.Clear(); pending.Clear();
        if (Scenario == "长文本") Accept(new(new DateTime(2026, 10, 18), "RX", System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("长文本验证 · temperature=23.5°C / 状态正常 / ", 30)))));
        else if (Scenario != "空列表") { var scenarioSource = new MockSerialSessionService(); for (int i = 0, count = Scenario.StartsWith("10,") ? 10000 : 24; i < count; i++) Accept(scenarioSource.Receive()); }
        SelectedFrame = Traffic.FirstOrDefault(); Changed(nameof(SelectedFrame)); Changed(nameof(TrafficSummary)); Mark("场景", $"已加载：{Scenario}");
    }
    public RelayCommand ConnectCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand SendCommand { get; }
    public RelayCommand PauseCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand ResetCountersCommand { get; }
    public RelayCommand LoadScenarioCommand { get; }
    public RelayCommand FaultCommand { get; }
    public RelayCommand ThemeProbeCommand { get; }
    public RelayCommand ExportCommand { get; }
    public RelayCommand AddCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand DuplicateCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand SendSelectedCommand { get; }
    public RelayCommand AddFrameCommand { get; }
    public RelayCommand FocusSearchCommand { get; }
    private string SettingsPath => settingsPath;
    public sealed record SavedSettings(string Port, string BaudRate, string DataBits, string StopBits, string Parity, string Handshake, bool Dtr, bool Rts, bool HexDisplay, bool ShowTimestamp, bool Wrap, string SendText, string SendMode, string Ending, CommandItem[] Commands);
    private void RestoreSettings()
    {
        try
        {
            if (!System.IO.File.Exists(SettingsPath)) return;
            var s = System.Text.Json.JsonSerializer.Deserialize<SavedSettings>(System.IO.File.ReadAllText(SettingsPath)) ?? throw new FormatException("配置为空");
            if (Ports.Contains(s.Port)) Port = s.Port;
            BaudRate = s.BaudRate;
            DataBits = DataBitsOptions.Contains(s.DataBits) ? s.DataBits : "8";
            StopBits = StopBitsOptions.Contains(s.StopBits) ? s.StopBits : "1";
            Parity = Parities.Contains(s.Parity) ? s.Parity : "None";
            Handshake = Handshakes.Contains(s.Handshake) ? s.Handshake : "None";
            Dtr = s.Dtr; Rts = CanSetRts && s.Rts;
            HexDisplay = s.HexDisplay; ShowTimestamp = s.ShowTimestamp; Wrap = s.Wrap;
            SendText = s.SendText ?? ""; SendMode = SendModes.Contains(s.SendMode) ? s.SendMode : "HEX"; Ending = Endings.Contains(s.Ending) ? s.Ending : "无";
            Commands.Clear(); foreach (var c in s.Commands ?? []) Commands.Add(c);
            SelectedCommand = Commands.FirstOrDefault();
        }
        catch (Exception ex) { Status = $"配置读取失败，使用默认值：{ex.Message}"; }
    }
    private void SaveSettings()
    {
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SettingsPath)!);
            var s = new SavedSettings(Port, BaudRate, DataBits, StopBits, Parity, Handshake, Dtr, Rts, HexDisplay, ShowTimestamp, Wrap, SendText, SendMode, Ending, Commands.ToArray());
            System.IO.File.WriteAllText(SettingsPath + ".tmp", System.Text.Json.JsonSerializer.Serialize(s, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            System.IO.File.Move(SettingsPath + ".tmp", SettingsPath, true);
        }
        catch (Exception ex) { MessageBox.Show($"配置保存失败：{ex.Message}", "SerialLink"); }
    }
    public void Dispose() { timer.Stop(); if (service is not MockSerialSessionService) SaveSettings(); try { Disconnect(); } catch { } }
}
