using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace SerialLink.Core.Models;

public enum ConnectionStatusKind
{
    Disconnected,
    Connected,
    Faulted
}

public static class PacketModes
{
    public const string RawChunk = "原始块";
    public const string IdleTimeout = "空闲超时";
    public const string NewLine = "换行符";

    public static readonly string[] All = [RawChunk, IdleTimeout, NewLine];
}

public sealed record PortInfo(string PortName, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed record SerialSettings(
    string Port,
    int BaudRate,
    int DataBits,
    string StopBits,
    string Parity,
    string Handshake,
    bool Dtr,
    bool Rts);

public sealed record RawRxChunk(DateTime Timestamp, byte[] Bytes);

public sealed record TrafficFrame(
    DateTime Timestamp,
    string Direction,
    byte[] Bytes,
    string? DecodedText = null)
{
    public string Hex => BitConverter.ToString(Bytes).Replace('-', ' ');
    public string Text => DecodedText ?? Encoding.UTF8.GetString(Bytes);
    public int ByteCount => Bytes.Length;
}

public sealed class CommandItem : INotifyPropertyChanged
{
    private bool enabled = true;
    private string name = "新指令";
    private string mode = "HEX";
    private string data = "";
    private string ending = "无";
    private int delayMs = 100;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool Enabled
    {
        get => enabled;
        set => Set(ref enabled, value);
    }

    public string Name
    {
        get => name;
        set => Set(ref name, value);
    }

    public string Mode
    {
        get => mode;
        set => Set(ref mode, string.IsNullOrWhiteSpace(value) ? "HEX" : value);
    }

    public string Data
    {
        get => data;
        set => Set(ref data, value ?? "");
    }

    public string Ending
    {
        get => ending;
        set => Set(ref ending, string.IsNullOrWhiteSpace(value) ? "无" : value);
    }

    public int DelayMs
    {
        get => delayMs;
        set => Set(ref delayMs, Math.Clamp(value, 0, 600_000));
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed record SavedSettings(
    string Port,
    string BaudRate,
    string DataBits,
    string StopBits,
    string Parity,
    string Handshake,
    bool Dtr,
    bool Rts,
    bool HexDisplay,
    bool ShowTimestamp,
    bool Wrap,
    string SendText,
    string SendMode,
    string Ending,
    CommandItem[] Commands,
    string? TextEncoding = null,
    string? PacketMode = null,
    int? IdleTimeoutMs = null,
    int? PeriodicIntervalMs = null,
    int? PeriodicTargetCount = null);
