using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using SerialLink.Core.Framing;
using SerialLink.Core.Models;
using SerialLink.Core.Parsing;
using SerialLink.Core.Services;
using SerialLink.Core.Storage;

namespace SerialLink.App.ViewModels;

public sealed class RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null) : ICommand
{
    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute == null ? null : _ => canExecute())
    {
    }

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) { if (CanExecute(parameter)) execute(parameter); }
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    public const int MaxVisibleFrames = 10_000;

    private readonly ISerialSessionService service;
    private readonly SendScheduler scheduler;
    private readonly FrameAssembler frameAssembler = new();
    private readonly string settingsPath;
    private readonly DispatcherTimer rxTimer;
    private readonly List<RelayCommand> relayCommands = [];
    private readonly List<RawRxChunk> rxDrainBuffer = new(256);
    private readonly Queue<TrafficFrame> pending = new();

    private CancellationTokenSource? periodicCts;
    private CancellationTokenSource? batchCts;

    private long rx, tx, lastReportedDroppedChunks;
    private int errors, periodicSentCount;
    private bool connected, paused, streaming, hexDisplay = true, showTimestamp = true, wrap = true, dtr, rts;
    private bool periodicEnabled, batchLoop, isBatchRunning;
    private bool isAlertOpen;
    private ConnectionStatusKind connectionState = ConnectionStatusKind.Disconnected;

    private string search = "", directionFilter = "全部", sendText = "", sendMode = "HEX", ending = "无";
    private string status = "就绪 · 请选择串口", baudRate = "115200", handshake = "None";
    private string dataBits = "8", stopBits = "1", parity = "None";
    private string textEncoding = TextEncodings.Utf8, packetMode = PacketModes.RawChunk;
    private string port = "", scenario = "标准帧 · 24 条";
    private string alertTitle = "", alertMessage = "", alertSeverity = "Info";

    private double? idleTimeoutMs = 20;
    private double? periodicIntervalMs = 1000;
    private double? periodicTargetCount = 0;

    private CommandItem? selectedCommand;
    private TrafficFrame? selectedFrame;

    public MainViewModel(ISerialSessionService session, string? configurationPath = null)
    {
        service = session;
        scheduler = new SendScheduler(service);
        service.Faulted += OnServiceFaulted;

        settingsPath = configurationPath ?? System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SerialLink",
            "settings.json");

        Ports = new ObservableCollection<PortInfo>(service.GetPorts());
        Port = Ports.FirstOrDefault()?.PortName ?? "";

        TrafficView = CollectionViewSource.GetDefaultView(Traffic);
        TrafficView.Filter = FilterTraffic;

        ConnectCommand = Make(ToggleConnection);
        RefreshCommand = Make(() => RefreshPorts(isHotplug: false));
        SendCommand = Make(() => _ = SendOnceAsync(), () => connected && InputError.Length == 0);
        PauseCommand = Make(TogglePause);
        ClearCommand = Make(ClearTraffic);
        ResetCountersCommand = Make(ResetCounters);
        DismissAlertCommand = Make(() => IsAlertOpen = false);
        LoadScenarioCommand = Make(LoadScenario, () => service is MockSerialSessionService);
        FaultCommand = Make(InjectFault);
        ExportCommand = Make(ExportTraffic);

        AddCommand = Make(() =>
        {
            var c = new CommandItem { Name = $"指令 {Commands.Count + 1}" };
            Commands.Add(c);
            SelectedCommand = c;
            Status = "已新增，可双击单元格编辑";
        });
        RemoveCommand = Make(() =>
        {
            if (SelectedCommand is not { } c) return;
            var i = Commands.IndexOf(c);
            Commands.Remove(c);
            SelectedCommand = Commands.ElementAtOrDefault(Math.Min(i, Commands.Count - 1));
            Status = "已删除指令";
        }, () => SelectedCommand != null && !IsBatchRunning);
        DuplicateCommand = Make(() =>
        {
            if (SelectedCommand is not { } c) return;
            var copy = new CommandItem
            {
                Name = c.Name + " 副本",
                Mode = c.Mode,
                Data = c.Data,
                Ending = c.Ending,
                DelayMs = c.DelayMs,
                Enabled = c.Enabled
            };
            Commands.Add(copy);
            SelectedCommand = copy;
        }, () => SelectedCommand != null && !IsBatchRunning);
        MoveUpCommand = Make(() => Move(-1), () => SelectedCommand != null && Commands.IndexOf(SelectedCommand) > 0 && !IsBatchRunning);
        MoveDownCommand = Make(() => Move(1), () => SelectedCommand != null && Commands.IndexOf(SelectedCommand) < Commands.Count - 1 && !IsBatchRunning);

        SendSelectedCommand = Make(
            () => _ = SendCommandItemAsync(SelectedCommand),
            () => connected && SelectedCommand != null);
        SendRowCommand = new RelayCommand(
            p => { if (p is CommandItem item) _ = SendCommandItemAsync(item); },
            p => connected && p is CommandItem);

        RunCommandsCommand = Make(() => _ = ToggleBatchRunAsync(), () => connected && (IsBatchRunning || Commands.Any(c => c.Enabled)));
        ImportCommandsCommand = Make(ImportCommands);
        ExportCommandsCommand = Make(ExportCommands);
        CopySelectedFrameHexCommand = Make(CopySelectedFrameHex, () => SelectedFrame != null);
        AddFrameCommand = Make(() =>
        {
            if (SelectedFrame is not { } f) return;
            var c = new CommandItem { Name = "来自选中帧", Mode = "HEX", Data = f.Hex };
            Commands.Add(c);
            SelectedCommand = c;
            Status = "选中帧已加入指令表";
            RaiseToast("已加入指令表", "指令表", "Success");
        }, () => SelectedFrame != null);
        FocusSearchCommand = Make(() => FocusSearchRequested?.Invoke());

        if (service is MockSerialSessionService)
        {
            Commands.Add(new CommandItem { Name = "测试指令", Mode = "HEX", Data = "01 03 00 00 00 02", Ending = "无", DelayMs = 100 });
            SelectedCommand = Commands[0];
            SendText = "01 03 00 00 00 02";
        }

        rxTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
        rxTimer.Tick += OnRxTimerTick;
        rxTimer.Start();

        if (service is MockSerialSessionService)
        {
            LoadScenario();
        }
        else
        {
            streaming = true;
            RestoreSettings();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? FocusSearchRequested;
    public event Action<string, string, string>? ToastRequested;

    public Func<string?>? ExportPathRequested { get; set; }
    public Func<string?>? ImportCommandsPathRequested { get; set; }
    public Func<string?>? ExportCommandsPathRequested { get; set; }
    public Action<string>? CopyTextRequested { get; set; }
    public Action<string, string>? ErrorDialogRequested { get; set; }

    public RelayCommand ConnectCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand SendCommand { get; }
    public RelayCommand PauseCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand ResetCountersCommand { get; }
    public RelayCommand DismissAlertCommand { get; }
    internal RelayCommand LoadScenarioCommand { get; }
    internal RelayCommand FaultCommand { get; }
    public RelayCommand ExportCommand { get; }
    public RelayCommand AddCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand DuplicateCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand SendSelectedCommand { get; }
    public RelayCommand SendRowCommand { get; }
    public RelayCommand RunCommandsCommand { get; }
    public RelayCommand ImportCommandsCommand { get; }
    public RelayCommand ExportCommandsCommand { get; }
    public RelayCommand CopySelectedFrameHexCommand { get; }
    public RelayCommand AddFrameCommand { get; }
    public RelayCommand FocusSearchCommand { get; }

    public string Status { get => status; private set => Set(ref status, value); }
    public string Counters => $"RX {rx:N0} B  |  TX {tx:N0} B  |  错误 {errors}  |  {TextEncoding}";
    public string TrafficSummary => $"显示 {(TrafficView as CollectionView)?.Count ?? Traffic.Count:N0} / {Traffic.Count:N0} 帧 · 暂存 {pending.Count:N0} · {(Paused ? "已暂停显示" : "实时视图")}";
    public string ConnectionAction => connected ? "断开连接" : "打开串口";
    public bool CanConfigure => !connected;
    public string PauseAction => Paused ? "继续" : "暂停";
    public string BatchRunAction => IsBatchRunning ? "停止执行" : "顺序发送";

    public ConnectionStatusKind ConnectionState
    {
        get => connectionState;
        private set
        {
            if (Set(ref connectionState, value))
            {
                Changed(nameof(ConnectionBadgeText));
            }
        }
    }

    public string ConnectionBadgeText => ConnectionState switch
    {
        ConnectionStatusKind.Connected => "已连接",
        ConnectionStatusKind.Faulted => "异常断开",
        _ => "未连接"
    };

    public bool IsAlertOpen { get => isAlertOpen; set => Set(ref isAlertOpen, value); }
    public string AlertTitle { get => alertTitle; private set => Set(ref alertTitle, value); }
    public string AlertMessage { get => alertMessage; private set => Set(ref alertMessage, value); }
    public string AlertSeverity { get => alertSeverity; private set => Set(ref alertSeverity, value); }

    public bool Paused
    {
        get => paused;
        private set
        {
            if (Set(ref paused, value)) Changed(nameof(PauseAction));
        }
    }

    public bool Streaming
    {
        get => streaming;
        set
        {
            if (Set(ref streaming, value))
                Status = value ? "实时接收已启用（连接后生效）" : "实时读取已关闭，驱动缓存有限；如需持续接收请使用“暂停”暂停显示";
        }
    }

    public bool HexDisplay { get => hexDisplay; set => Set(ref hexDisplay, value); }
    public bool ShowTimestamp { get => showTimestamp; set => Set(ref showTimestamp, value); }
    public bool Wrap { get => wrap; set => Set(ref wrap, value); }
    public bool Dtr { get => dtr; set => Set(ref dtr, value); }
    public bool Rts { get => rts; set => Set(ref rts, value); }

    public string Handshake
    {
        get => handshake;
        set
        {
            if (Set(ref handshake, value))
            {
                if (!CanSetRts) Rts = false;
                Changed(nameof(CanSetRts));
            }
        }
    }

    public bool CanSetRts => Handshake != "RTS/CTS";
    public string BaudRate { get => baudRate; set => Set(ref baudRate, value); }

    public string Port
    {
        get => port;
        set => Set(ref port, value ?? "");
    }

    public string DataBits { get => dataBits; set => Set(ref dataBits, value); }
    public string StopBits { get => stopBits; set => Set(ref stopBits, value); }
    public string Parity { get => parity; set => Set(ref parity, value); }

    public string TextEncoding
    {
        get => textEncoding;
        set
        {
            var normalized = TextEncodings.All.Contains(value) ? value : TextEncodings.Utf8;
            if (Set(ref textEncoding, normalized))
            {
                frameAssembler.EncodingName = normalized;
                Changed(nameof(Counters));
                Changed(nameof(SelectedFrameDecodedText));
                InputChanged();
            }
        }
    }

    public string PacketMode
    {
        get => packetMode;
        set
        {
            var normalized = PacketModes.All.Contains(value) ? value : PacketModes.RawChunk;
            if (Set(ref packetMode, normalized))
            {
                var flushed = frameAssembler.FlushAll();
                if (flushed != null) AcceptBatch([flushed]);
                frameAssembler.PacketMode = normalized;
                Changed(nameof(IsIdleTimeoutMode));
            }
        }
    }

    public bool IsIdleTimeoutMode => PacketMode == PacketModes.IdleTimeout;

    public double? IdleTimeoutMs
    {
        get => idleTimeoutMs;
        set
        {
            var clamped = value.HasValue ? Math.Clamp(Math.Round(value.Value), 5, 5000) : 20;
            if (Set(ref idleTimeoutMs, clamped))
            {
                frameAssembler.IdleTimeoutMs = (int)clamped;
            }
        }
    }

    public bool PeriodicEnabled
    {
        get => periodicEnabled;
        set
        {
            if (Set(ref periodicEnabled, value))
            {
                if (value) StartPeriodicSend();
                else StopPeriodicSend();
            }
        }
    }

    public double? PeriodicIntervalMs
    {
        get => periodicIntervalMs;
        set => Set(ref periodicIntervalMs, value.HasValue ? Math.Clamp(Math.Round(value.Value), 10, 600_000) : 1000);
    }

    public double? PeriodicTargetCount
    {
        get => periodicTargetCount;
        set => Set(ref periodicTargetCount, value.HasValue ? Math.Clamp(Math.Round(value.Value), 0, 1_000_000) : 0);
    }

    public int PeriodicSentCount
    {
        get => periodicSentCount;
        private set
        {
            if (Set(ref periodicSentCount, value)) Changed(nameof(PeriodicProgressText));
        }
    }

    public string PeriodicProgressText
    {
        get
        {
            var target = (int)(PeriodicTargetCount ?? 0);
            if (!PeriodicEnabled && PeriodicSentCount == 0) return target == 0 ? "定时：未运行（无限）" : $"定时：未运行（0/{target}）";
            return target == 0 ? $"定时：已发 {PeriodicSentCount} 次" : $"定时：{PeriodicSentCount} / {target}";
        }
    }

    public bool BatchLoop { get => batchLoop; set => Set(ref batchLoop, value); }

    public bool IsBatchRunning
    {
        get => isBatchRunning;
        private set
        {
            if (Set(ref isBatchRunning, value))
            {
                Changed(nameof(BatchRunAction));
                RefreshCommands();
            }
        }
    }

    internal string Scenario { get => scenario; set => Set(ref scenario, value); }

    public string[] BaudRates { get; } = ["9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600"];
    public string[] DataBitsOptions { get; } = ["5", "6", "7", "8"];
    public string[] StopBitsOptions { get; } = ["1", "1.5", "2"];
    public string[] Parities { get; } = ["None", "Odd", "Even", "Mark", "Space"];
    public string[] Handshakes { get; } = ["None", "RTS/CTS", "XON/XOFF"];
    public string[] TextEncodingOptions { get; } = TextEncodings.All;
    public string[] PacketModeOptions { get; } = PacketModes.All;
    public string[] DirectionFilters { get; } = ["全部", "RX", "TX"];
    internal string[] Scenarios { get; } = ["标准帧 · 24 条", "空列表", "长文本", "10,000 条日志"];
    public string[] SendModes { get; } = Payload.SendModes;
    public string[] Endings { get; } = Payload.Endings;

    public ObservableCollection<PortInfo> Ports { get; }
    public TrafficCollection<TrafficFrame> Traffic { get; } = [];
    public ICollectionView TrafficView { get; }
    public ObservableCollection<CommandItem> Commands { get; } = [];

    public CommandItem? SelectedCommand
    {
        get => selectedCommand;
        set
        {
            if (Set(ref selectedCommand, value)) RefreshCommands();
        }
    }

    public TrafficFrame? SelectedFrame
    {
        get => selectedFrame;
        set
        {
            if (Set(ref selectedFrame, value))
            {
                Changed(nameof(HasSelectedFrame));
                Changed(nameof(SelectedFrameDirection));
                Changed(nameof(SelectedFrameTimestamp));
                Changed(nameof(SelectedFrameByteCount));
                Changed(nameof(SelectedFrameHex));
                Changed(nameof(SelectedFrameDecodedText));
                RefreshCommands();
            }
        }
    }

    public bool HasSelectedFrame => SelectedFrame != null;
    public string SelectedFrameDirection => SelectedFrame?.Direction ?? "—";
    public string SelectedFrameTimestamp => SelectedFrame != null ? SelectedFrame.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff") : "—";
    public string SelectedFrameByteCount => SelectedFrame != null ? $"{SelectedFrame.Bytes.Length} B" : "—";
    public string SelectedFrameHex => SelectedFrame?.Hex ?? "未选中任何帧";
    public string SelectedFrameDecodedText => SelectedFrame != null
        ? TextEncodings.Resolve(TextEncoding).GetString(SelectedFrame.Bytes)
        : "请在左侧接收监视器中点击任意帧";

    public string Search
    {
        get => search;
        set
        {
            if (Set(ref search, value))
            {
                TrafficView.Refresh();
                Changed(nameof(TrafficSummary));
                Status = $"当前过滤：{(string.IsNullOrEmpty(value) ? "全部" : value)}";
            }
        }
    }

    public string DirectionFilter
    {
        get => directionFilter;
        set
        {
            if (Set(ref directionFilter, string.IsNullOrEmpty(value) ? "全部" : value))
            {
                TrafficView.Refresh();
                Changed(nameof(TrafficSummary));
            }
        }
    }

    public string SendText { get => sendText; set { if (Set(ref sendText, value)) InputChanged(); } }
    public string SendMode { get => sendMode; set { if (Set(ref sendMode, value)) InputChanged(); } }
    public string Ending { get => ending; set { if (Set(ref ending, value)) InputChanged(); } }

    public string InputError
    {
        get
        {
            try
            {
                _ = Payload.Parse(SendText, SendMode, Ending, TextEncoding);
                return "";
            }
            catch (FormatException ex)
            {
                return ex.Message;
            }
        }
    }

    public string Preview
    {
        get
        {
            try
            {
                return "发送预览  " + BitConverter.ToString(Payload.Parse(SendText, SendMode, Ending, TextEncoding)).Replace('-', ' ');
            }
            catch (FormatException)
            {
                return "输入无效，已禁用发送";
            }
        }
    }

    public void RefreshPorts(bool isHotplug)
    {
        var previous = Port;
        try
        {
            var available = service.GetPorts();
            Ports.Clear();
            foreach (var p in available) Ports.Add(p);

            if (!string.IsNullOrEmpty(previous) && Ports.Any(p => p.PortName == previous))
            {
                Port = previous;
            }
            else
            {
                Port = Ports.FirstOrDefault()?.PortName ?? "";
                if (connected)
                {
                    HandleDeviceError(new IOException($"设备 {previous} 已断开连接"));
                    return;
                }
            }

            if (!isHotplug) Status = "已刷新串口列表";
            else if (Ports.Count > 0) RaiseToast($"串口列表已更新（共 {Ports.Count} 个）", "设备变更", "Info");
        }
        catch (Exception ex)
        {
            Status = $"刷新失败：{ex.Message}";
        }
    }

    public void Dispose()
    {
        rxTimer.Stop();
        StopPeriodicSend();
        StopBatchRun();
        service.Faulted -= OnServiceFaulted;
        if (service is not MockSerialSessionService)
        {
            SaveSettings();
        }
        try { Disconnect(); } catch { }
        scheduler.Dispose();
    }

    private bool FilterTraffic(object obj)
    {
        if (obj is not TrafficFrame f) return false;
        if (DirectionFilter != "全部" && !string.Equals(f.Direction, DirectionFilter, StringComparison.Ordinal))
            return false;
        if (string.IsNullOrWhiteSpace(Search)) return true;
        return f.Hex.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || f.Text.Contains(Search, StringComparison.OrdinalIgnoreCase);
    }

    private void InputChanged()
    {
        Changed(nameof(InputError));
        Changed(nameof(Preview));
        RefreshCommands();
    }

    private void ToggleConnection()
    {
        if (connected)
        {
            Disconnect();
            Status = "串口连接已关闭";
            return;
        }

        if (!int.TryParse(BaudRate, out var baud) || baud <= 0)
        {
            Status = "波特率必须为正整数";
            ShowAlert("参数错误", Status, "Warning");
            return;
        }

        try
        {
            frameAssembler.Reset();
            frameAssembler.EncodingName = TextEncoding;
            frameAssembler.PacketMode = PacketMode;
            frameAssembler.IdleTimeoutMs = (int)(IdleTimeoutMs ?? 20);

            service.Configure(new SerialSettings(Port, baud, int.Parse(DataBits), StopBits, Parity, Handshake, Dtr, Rts));
            service.Connect(Port);
            connected = true;
            lastReportedDroppedChunks = 0;
            ConnectionState = ConnectionStatusKind.Connected;
            IsAlertOpen = false;
            ConnectionChanged();
            Status = $"已连接 {Port} · {BaudRate}, {DataBits}, {Parity}, {StopBits}";
        }
        catch (Exception ex)
        {
            HandleDeviceError(ex);
        }
    }

    private void Disconnect()
    {
        StopPeriodicSend();
        StopBatchRun();
        var tail = frameAssembler.FlushAll();
        if (tail != null) AcceptBatch([tail]);

        try
        {
            service.Disconnect();
        }
        finally
        {
            connected = false;
            if (ConnectionState != ConnectionStatusKind.Faulted)
                ConnectionState = ConnectionStatusKind.Disconnected;
            ConnectionChanged();
        }
    }

    private void OnServiceFaulted(Exception ex)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => HandleDeviceError(ex));
        }
        else
        {
            HandleDeviceError(ex);
        }
    }

    private void HandleDeviceError(Exception ex)
    {
        ConnectionState = ConnectionStatusKind.Faulted;
        try { Disconnect(); } catch { }
        errors++;
        Changed(nameof(Counters));
        Status = $"串口操作失败：{ex.Message}";
        ShowAlert("串口异常", ex.Message, "Error");
    }

    private void ConnectionChanged()
    {
        Changed(nameof(ConnectionAction));
        Changed(nameof(CanConfigure));
        RefreshCommands();
    }

    private async Task SendOnceAsync()
    {
        if (!connected)
        {
            Status = "请先打开串口";
            return;
        }

        try
        {
            var payload = Payload.Parse(SendText, SendMode, Ending, TextEncoding);
            var frame = await scheduler.SendAsync(payload, TextEncoding);
            AcceptBatch([frame]);
            Status = "TX 已发送";
        }
        catch (FormatException ex)
        {
            Status = ex.Message;
            ShowAlert("发送格式错误", ex.Message, "Warning");
        }
        catch (Exception ex)
        {
            HandleDeviceError(ex);
        }
    }

    private async Task SendCommandItemAsync(CommandItem? item)
    {
        if (item == null) return;
        if (!connected)
        {
            Status = "请先打开串口";
            return;
        }
        if (!item.Enabled)
        {
            Status = "该指令未启用";
            ShowAlert("指令未启用", $"“{item.Name}”当前未勾选启用。", "Info");
            return;
        }

        try
        {
            var payload = Payload.Parse(item.Data, item.Mode, item.Ending, TextEncoding);
            var frame = await scheduler.SendAsync(payload, TextEncoding);
            AcceptBatch([frame]);
            Status = $"已发送指令：{item.Name}";
        }
        catch (FormatException ex)
        {
            Status = $"指令“{item.Name}”格式错误：{ex.Message}";
            ShowAlert("指令格式错误", Status, "Warning");
        }
        catch (Exception ex)
        {
            HandleDeviceError(ex);
        }
    }

    private void StartPeriodicSend()
    {
        StopPeriodicSend(resetToggle: false);
        if (!connected)
        {
            Status = "请先打开串口后再开启定时发送";
            periodicEnabled = false;
            Changed(nameof(PeriodicEnabled));
            return;
        }
        if (InputError.Length > 0)
        {
            Status = $"发送内容无效：{InputError}";
            periodicEnabled = false;
            Changed(nameof(PeriodicEnabled));
            return;
        }

        PeriodicSentCount = 0;
        var cts = new CancellationTokenSource();
        periodicCts = cts;
        _ = RunPeriodicLoopAsync(cts.Token);
    }

    private void StopPeriodicSend(bool resetToggle = true)
    {
        if (periodicCts != null)
        {
            try { periodicCts.Cancel(); } catch { }
            periodicCts.Dispose();
            periodicCts = null;
        }
        if (resetToggle && periodicEnabled)
        {
            periodicEnabled = false;
            Changed(nameof(PeriodicEnabled));
        }
        Changed(nameof(PeriodicProgressText));
    }

    private async Task RunPeriodicLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && connected)
            {
                var target = (int)(PeriodicTargetCount ?? 0);
                if (target > 0 && PeriodicSentCount >= target) break;

                byte[] payload;
                try
                {
                    payload = Payload.Parse(SendText, SendMode, Ending, TextEncoding);
                }
                catch (FormatException ex)
                {
                    Status = $"定时发送已停止：{ex.Message}";
                    ShowAlert("定时发送停止", ex.Message, "Warning");
                    break;
                }

                var frame = await scheduler.SendAsync(payload, TextEncoding, ct);
                AcceptBatch([frame]);
                PeriodicSentCount++;

                if (target > 0 && PeriodicSentCount >= target)
                {
                    Status = $"定时发送已完成（{PeriodicSentCount} 次）";
                    break;
                }

                var delayMs = Math.Clamp((int)(PeriodicIntervalMs ?? 1000), 10, 600_000);
                await Task.Delay(delayMs, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by user or disconnect
        }
        catch (Exception ex)
        {
            HandleDeviceError(ex);
        }
        finally
        {
            if (periodicEnabled)
            {
                periodicEnabled = false;
                Changed(nameof(PeriodicEnabled));
            }
            Changed(nameof(PeriodicProgressText));
        }
    }

    private async Task ToggleBatchRunAsync()
    {
        if (IsBatchRunning)
        {
            StopBatchRun();
            Status = "已停止指令队列执行";
            return;
        }

        if (!connected)
        {
            Status = "请先打开串口";
            return;
        }

        var enabledItems = Commands.Where(c => c.Enabled).ToList();
        if (enabledItems.Count == 0)
        {
            Status = "没有启用的指令可发送";
            return;
        }

        var cts = new CancellationTokenSource();
        batchCts = cts;
        IsBatchRunning = true;

        try
        {
            do
            {
                var snapshot = Commands.Where(c => c.Enabled).ToList();
                if (snapshot.Count == 0) break;

                foreach (var item in snapshot)
                {
                    cts.Token.ThrowIfCancellationRequested();
                    SelectedCommand = item;
                    var payload = Payload.Parse(item.Data, item.Mode, item.Ending, TextEncoding);
                    var frame = await scheduler.SendAsync(payload, TextEncoding, cts.Token);
                    AcceptBatch([frame]);
                    Status = $"队列发送：{item.Name}";

                    if (item.DelayMs > 0)
                        await Task.Delay(item.DelayMs, cts.Token);
                }
            }
            while (BatchLoop && !cts.Token.IsCancellationRequested && connected);

            if (!cts.Token.IsCancellationRequested)
                Status = "指令队列执行完成";
        }
        catch (OperationCanceledException)
        {
            // Cancelled cleanly
        }
        catch (FormatException ex)
        {
            Status = $"指令格式错误：{ex.Message}";
            ShowAlert("队列发送已中止", ex.Message, "Warning");
        }
        catch (Exception ex)
        {
            HandleDeviceError(ex);
        }
        finally
        {
            StopBatchRun();
        }
    }

    private void StopBatchRun()
    {
        if (batchCts != null)
        {
            try { batchCts.Cancel(); } catch { }
            batchCts.Dispose();
            batchCts = null;
        }
        IsBatchRunning = false;
    }

    private void OnRxTimerTick(object? sender, EventArgs e)
    {
        if (!connected || !Streaming) return;

        try
        {
            rxDrainBuffer.Clear();
            var drained = service.DrainReceived(rxDrainBuffer, 256);
            var batch = new List<TrafficFrame>();

            for (var i = 0; i < drained; i++)
            {
                var chunk = rxDrainBuffer[i];
                var frames = frameAssembler.Push(chunk.Timestamp, chunk.Bytes);
                if (frames.Count > 0) batch.AddRange(frames);
            }

            var flushed = frameAssembler.FlushIfIdle(DateTime.Now);
            if (flushed != null) batch.Add(flushed);

            if (batch.Count > 0) AcceptBatch(batch);

            var dropped = service.DroppedRxChunks;
            if (dropped > lastReportedDroppedChunks)
            {
                lastReportedDroppedChunks = dropped;
                ShowAlert("接收背压告警", $"底层接收通道已累计丢弃 {dropped:N0} 个数据块。", "Warning");
            }
        }
        catch (Exception ex)
        {
            HandleDeviceError(ex);
        }
    }

    private void TogglePause()
    {
        Paused = !Paused;
        if (!Paused && pending.Count > 0)
        {
            var flushed = pending.ToArray();
            pending.Clear();
            Traffic.AddRangeAndTrim(flushed, MaxVisibleFrames);
        }
        Changed(nameof(TrafficSummary));
        Status = Paused ? "已暂停显示，接收计数继续" : "已恢复显示";
    }

    private void ClearTraffic()
    {
        Traffic.Clear();
        pending.Clear();
        SelectedFrame = null;
        Changed(nameof(TrafficSummary));
        Status = "显示已清空，字节计数保留";
    }

    private void ResetCounters()
    {
        rx = tx = errors = 0;
        Changed(nameof(Counters));
        Status = "计数已清零，显示保留";
    }

    private void InjectFault()
    {
        HandleDeviceError(new IOException("测试断开：连接已关闭，发送禁用，日志保留（故障注入）"));
    }

    private void ExportTraffic()
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SerialLink.Validation");
            System.IO.Directory.CreateDirectory(dir);
            var path = ExportPathRequested != null ? ExportPathRequested() : System.IO.Path.Combine(dir, "traffic.txt");
            if (path == null) return;

            System.IO.File.WriteAllLines(
                path,
                TrafficView.Cast<TrafficFrame>().Select(f => $"{f.Timestamp:O}\t{f.Direction}\t{f.Hex}"));
            Status = $"已导出当前视图：{path}";
            RaiseToast("已导出日志视图", "导出成功", "Success");
        }
        catch (Exception ex)
        {
            Status = $"导出失败：{ex.Message}";
            ShowAlert("导出失败", ex.Message, "Error");
        }
    }

    private void ImportCommands()
    {
        try
        {
            var path = ImportCommandsPathRequested?.Invoke();
            if (string.IsNullOrWhiteSpace(path)) return;
            var imported = SettingsStore.LoadCommands(path);
            Commands.Clear();
            foreach (var item in imported) Commands.Add(item);
            SelectedCommand = Commands.FirstOrDefault();
            RefreshCommands();
            Status = $"已导入 {Commands.Count} 条指令";
            RaiseToast($"已导入 {Commands.Count} 条指令", "指令表", "Success");
        }
        catch (Exception ex)
        {
            Status = $"指令导入失败：{ex.Message}";
            ShowAlert("导入失败", ex.Message, "Error");
        }
    }

    private void ExportCommands()
    {
        try
        {
            var path = ExportCommandsPathRequested?.Invoke();
            if (string.IsNullOrWhiteSpace(path)) return;
            SettingsStore.SaveCommands(path, Commands);
            Status = $"已导出 {Commands.Count} 条指令";
            RaiseToast($"已导出 {Commands.Count} 条指令", "指令表", "Success");
        }
        catch (Exception ex)
        {
            Status = $"指令导出失败：{ex.Message}";
            ShowAlert("导出失败", ex.Message, "Error");
        }
    }

    private void CopySelectedFrameHex()
    {
        if (SelectedFrame is not { } frame) return;
        CopyTextRequested?.Invoke(frame.Hex);
    }

    private void Move(int delta)
    {
        if (SelectedCommand is not { } c) return;
        var index = Commands.IndexOf(c);
        var target = index + delta;
        if (target >= 0 && target < Commands.Count) Commands.Move(index, target);
        RefreshCommands();
    }

    private void AcceptBatch(IReadOnlyList<TrafficFrame> frames)
    {
        if (frames.Count == 0) return;

        List<TrafficFrame>? toDisplay = Paused ? null : new List<TrafficFrame>(frames.Count);
        foreach (var f in frames)
        {
            if (f.Direction == "RX") rx += f.Bytes.Length;
            else tx += f.Bytes.Length;

            if (Paused)
            {
                if (pending.Count == MaxVisibleFrames)
                {
                    pending.Dequeue();
                    errors++;
                    Status = "暂停缓存已满：最旧展示帧被丢弃（计数保留）";
                    ShowAlert("暂停缓存已满", "最旧暂存帧已覆盖，累计字节计数仍完整保留。", "Warning");
                }
                pending.Enqueue(f);
            }
            else
            {
                toDisplay!.Add(f);
            }
        }

        if (toDisplay is { Count: > 0 })
        {
            Traffic.AddRangeAndTrim(toDisplay, MaxVisibleFrames);
        }

        Changed(nameof(Counters));
        Changed(nameof(TrafficSummary));
    }

    private void LoadScenario()
    {
        Traffic.Clear();
        pending.Clear();
        if (Scenario == "长文本")
        {
            AcceptBatch([new TrafficFrame(
                new DateTime(2026, 10, 18),
                "RX",
                System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("长文本验证 · temperature=23.5°C / 状态正常 / ", 30))))]);
        }
        else if (Scenario != "空列表")
        {
            var mock = new MockSerialSessionService();
            var count = Scenario.StartsWith("10,") ? 10_000 : 24;
            var batch = new List<TrafficFrame>(count);
            for (var i = 0; i < count; i++) batch.Add(mock.NextMockFrame());
            AcceptBatch(batch);
        }

        SelectedFrame = Traffic.FirstOrDefault();
        Changed(nameof(TrafficSummary));
        Status = $"已加载：{Scenario}";
    }

    private void RestoreSettings()
    {
        try
        {
            var s = SettingsStore.Load(settingsPath);
            if (s == null) return;

            if (Ports.Any(p => p.PortName == s.Port)) Port = s.Port;
            BaudRate = s.BaudRate;
            DataBits = DataBitsOptions.Contains(s.DataBits) ? s.DataBits : "8";
            StopBits = StopBitsOptions.Contains(s.StopBits) ? s.StopBits : "1";
            Parity = Parities.Contains(s.Parity) ? s.Parity : "None";
            Handshake = Handshakes.Contains(s.Handshake) ? s.Handshake : "None";
            Dtr = s.Dtr;
            Rts = CanSetRts && s.Rts;
            HexDisplay = s.HexDisplay;
            ShowTimestamp = s.ShowTimestamp;
            Wrap = s.Wrap;
            SendText = s.SendText ?? "";
            SendMode = SendModes.Contains(s.SendMode) ? s.SendMode : "HEX";
            Ending = Endings.Contains(s.Ending) ? s.Ending : "无";

            if (!string.IsNullOrEmpty(s.TextEncoding)) TextEncoding = s.TextEncoding;
            if (!string.IsNullOrEmpty(s.PacketMode)) PacketMode = s.PacketMode;
            if (s.IdleTimeoutMs.HasValue) IdleTimeoutMs = s.IdleTimeoutMs.Value;
            if (s.PeriodicIntervalMs.HasValue) PeriodicIntervalMs = s.PeriodicIntervalMs.Value;
            if (s.PeriodicTargetCount.HasValue) PeriodicTargetCount = s.PeriodicTargetCount.Value;

            Commands.Clear();
            foreach (var c in s.Commands ?? []) Commands.Add(c);
            SelectedCommand = Commands.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Status = $"配置读取失败，使用默认值：{ex.Message}";
            ShowAlert("配置恢复异常", Status, "Warning");
        }
    }

    private void SaveSettings()
    {
        try
        {
            var s = new SavedSettings(
                Port,
                BaudRate,
                DataBits,
                StopBits,
                Parity,
                Handshake,
                Dtr,
                Rts,
                HexDisplay,
                ShowTimestamp,
                Wrap,
                SendText,
                SendMode,
                Ending,
                Commands.ToArray(),
                TextEncoding,
                PacketMode,
                (int)(IdleTimeoutMs ?? 20),
                (int)(PeriodicIntervalMs ?? 1000),
                (int)(PeriodicTargetCount ?? 0));
            SettingsStore.Save(settingsPath, s);
        }
        catch (Exception ex)
        {
            ErrorDialogRequested?.Invoke("配置保存失败", ex.Message);
        }
    }

    private void ShowAlert(string title, string message, string severity)
    {
        AlertTitle = title;
        AlertMessage = message;
        AlertSeverity = severity;
        IsAlertOpen = true;
    }

    private void RaiseToast(string message, string title, string severity)
        => ToastRequested?.Invoke(message, title, severity);

    private RelayCommand Make(Action run, Func<bool>? can = null)
    {
        var c = new RelayCommand(run, can);
        relayCommands.Add(c);
        return c;
    }

    private void RefreshCommands()
    {
        foreach (var c in relayCommands) c.Refresh();
    }

    private void Changed([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }
}
