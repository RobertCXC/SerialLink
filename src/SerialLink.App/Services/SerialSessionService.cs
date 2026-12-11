using System.IO;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using SerialLink.Core.Models;
using SerialLink.Core.Services;

namespace SerialLink.App.Services;

/// <summary>
/// Real System.IO.Ports session service with background RX draining into a bounded channel
/// and non-blocking async writes. Raw read chunks are preserved without altering bytes.
/// </summary>
public sealed partial class SerialSessionService : ISerialSessionService, IDisposable
{
    private const int RxChannelCapacity = 4096;
    private readonly object lifecycleLock = new();

    private SerialPort? port;
    private SerialSettings? settings;
    private Channel<RawRxChunk>? rxChannel;
    private CancellationTokenSource? readCts;
    private SemaphoreSlim? rxSignal;
    private Task? readTask;
    private long droppedRxChunks;

    public bool IsConnected => port?.IsOpen == true;
    public long DroppedRxChunks => Interlocked.Read(ref droppedRxChunks);
    public event Action<Exception>? Faulted;

    public IReadOnlyList<PortInfo> GetPorts()
    {
        var names = SerialPort.GetPortNames()
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p.Length)
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var friendlyMap = TryReadFriendlyPortNames();
        return names.Select(name =>
        {
            if (friendlyMap.TryGetValue(name, out var friendly) && !string.IsNullOrWhiteSpace(friendly))
            {
                var cleaned = friendly.Replace($"({name})", "", StringComparison.OrdinalIgnoreCase).Trim();
                var display = string.IsNullOrWhiteSpace(cleaned) ? name : $"{name} · {cleaned}";
                return new PortInfo(name, display);
            }
            return new PortInfo(name, name);
        }).ToArray();
    }

    public void Configure(SerialSettings value) => settings = value;

    public void Connect(string name)
    {
        Disconnect();
        var s = settings ?? throw new InvalidOperationException("串口配置尚未设置");
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("没有可用串口，请连接设备后刷新");

        var candidate = new SerialPort(
            name,
            s.BaudRate,
            Enum.Parse<Parity>(s.Parity),
            s.DataBits,
            s.StopBits switch
            {
                "1" => StopBits.One,
                "1.5" => StopBits.OnePointFive,
                "2" => StopBits.Two,
                _ => throw new ArgumentException("停止位无效")
            })
        {
            Handshake = s.Handshake switch
            {
                "RTS/CTS" => Handshake.RequestToSend,
                "XON/XOFF" => Handshake.XOnXOff,
                _ => Handshake.None
            },
            DtrEnable = s.Dtr,
            ReadTimeout = 100,
            WriteTimeout = 500
        };

        var channel = Channel.CreateBounded<RawRxChunk>(new BoundedChannelOptions(RxChannelCapacity)
        {
            SingleWriter = true,
            SingleReader = false,
            FullMode = BoundedChannelFullMode.DropWrite
        });
        var signal = new SemaphoreSlim(0, int.MaxValue);
        var cts = new CancellationTokenSource();

        try
        {
            if (s.Handshake != "RTS/CTS") candidate.RtsEnable = s.Rts;
            candidate.DataReceived += OnSerialDataReceived;
            candidate.ErrorReceived += OnSerialErrorReceived;
            candidate.Open();

            lock (lifecycleLock)
            {
                Interlocked.Exchange(ref droppedRxChunks, 0);
                port = candidate;
                rxChannel = channel;
                rxSignal = signal;
                readCts = cts;
                readTask = Task.Run(() => ReadLoopAsync(candidate, channel, signal, cts.Token));
            }
        }
        catch
        {
            candidate.DataReceived -= OnSerialDataReceived;
            candidate.ErrorReceived -= OnSerialErrorReceived;
            cts.Dispose();
            signal.Dispose();
            candidate.Dispose();
            throw;
        }
    }

    public int DrainReceived(List<RawRxChunk> destination, int maxItems = 256)
    {
        var channel = rxChannel;
        if (channel == null) return 0;

        var count = 0;
        while (count < maxItems && channel.Reader.TryRead(out var chunk))
        {
            destination.Add(chunk);
            count++;
        }
        return count;
    }

    public async Task<TrafficFrame> SendAsync(byte[] bytes, CancellationToken cancellationToken = default)
    {
        var p = port ?? throw new InvalidOperationException("串口未连接");
        if (!p.IsOpen) throw new InvalidOperationException("串口未连接");

        var payload = bytes.ToArray();
        await Task.Run(() => p.Write(payload, 0, payload.Length), cancellationToken).ConfigureAwait(false);
        return new TrafficFrame(DateTime.Now, "TX", payload);
    }

    public void Disconnect()
    {
        SerialPort? previousPort;
        CancellationTokenSource? previousCts;
        SemaphoreSlim? previousSignal;
        Task? previousTask;

        lock (lifecycleLock)
        {
            previousPort = port;
            previousCts = readCts;
            previousSignal = rxSignal;
            previousTask = readTask;
            port = null;
            readCts = null;
            rxSignal = null;
            readTask = null;
        }

        if (previousPort != null)
        {
            previousPort.DataReceived -= OnSerialDataReceived;
            previousPort.ErrorReceived -= OnSerialErrorReceived;
        }

        try { previousCts?.Cancel(); } catch { }
        try { previousSignal?.Release(); } catch { }
        try { previousPort?.Dispose(); } catch { }

        if (previousTask != null)
        {
            try { previousTask.Wait(TimeSpan.FromMilliseconds(250)); } catch { }
        }

        previousCts?.Dispose();
        previousSignal?.Dispose();
    }

    public void Dispose() => Disconnect();

    private void OnSerialDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        try { rxSignal?.Release(); } catch { }
    }

    private void OnSerialErrorReceived(object sender, SerialErrorReceivedEventArgs e)
    {
        // Surface hardware framing/overrun/RX overflow errors without blocking the serial threadpool callback.
        if (e.EventType is SerialError.RXOver or SerialError.Overrun)
            Interlocked.Increment(ref droppedRxChunks);
    }

    private async Task ReadLoopAsync(
        SerialPort activePort,
        Channel<RawRxChunk> channel,
        SemaphoreSlim signal,
        CancellationToken ct)
    {
        var buffer = new byte[65536];
        try
        {
            while (!ct.IsCancellationRequested && activePort.IsOpen)
            {
                var available = activePort.BytesToRead;
                if (available <= 0)
                {
                    await signal.WaitAsync(50, ct).ConfigureAwait(false);
                    continue;
                }

                var toRead = Math.Min(available, buffer.Length);
                var read = activePort.Read(buffer, 0, toRead);
                if (read <= 0) continue;

                var chunk = new RawRxChunk(DateTime.Now, buffer[..read]);
                if (!channel.Writer.TryWrite(chunk))
                {
                    Interlocked.Increment(ref droppedRxChunks);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on Disconnect
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            if (!ct.IsCancellationRequested && ReferenceEquals(port, activePort))
            {
                Faulted?.Invoke(ex);
            }
        }
        finally
        {
            channel.Writer.TryComplete();
        }
    }

    private static Dictionary<string, string> TryReadFriendlyPortNames()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!OperatingSystem.IsWindows()) return map;

        try
        {
            var portsClassGuid = new Guid("4d36e978-e325-11ce-bfc1-08002be10318");
            var handle = SetupDiGetClassDevs(ref portsClassGuid, IntPtr.Zero, IntPtr.Zero, DigcfPresent);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1)) return map;

            try
            {
                var devInfo = new SpDevinfoData { cbSize = (uint)Marshal.SizeOf<SpDevinfoData>() };
                uint index = 0;
                var nameBuffer = new char[512];
                while (SetupDiEnumDeviceInfo(handle, index++, ref devInfo))
                {
                    if (SetupDiGetDeviceRegistryProperty(
                        handle, ref devInfo, SpdrpFriendlyName, out _, nameBuffer, (uint)(nameBuffer.Length * 2), out var requiredBytes)
                        && requiredBytes > 2)
                    {
                        var charLen = Math.Min(nameBuffer.Length, (int)(requiredBytes / 2)) - 1;
                        if (charLen <= 0) continue;
                        var friendly = new string(nameBuffer, 0, charLen).TrimEnd('\0');
                        var match = ComPortRegex().Match(friendly);
                        if (match.Success)
                        {
                            map.TryAdd(match.Groups[1].Value.ToUpperInvariant(), friendly);
                        }
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(handle);
            }
        }
        catch
        {
            // Fall back to raw COM names when PnP metadata cannot be queried.
        }
        return map;
    }

    private const uint DigcfPresent = 0x00000002;
    private const uint SpdrpFriendlyName = 0x0000000C;

    [GeneratedRegex(@"\((COM\d+)\)", RegexOptions.IgnoreCase)]
    private static partial Regex ComPortRegex();

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevinfoData
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SpDevinfoData deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryProperty(
        IntPtr deviceInfoSet,
        ref SpDevinfoData deviceInfoData,
        uint property,
        out uint propertyRegDataType,
        [Out] char[] propertyBuffer,
        uint propertyBufferSize,
        out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);
}
