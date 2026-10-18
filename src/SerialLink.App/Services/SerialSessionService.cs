using System.IO.Ports;
namespace SerialLink.App.Services;

public sealed record SerialSettings(string Port, int BaudRate, int DataBits, string StopBits, string Parity, string Handshake, bool Dtr, bool Rts);

// Reads only bytes already buffered by the driver. A displayed RX record is a read chunk, not a protocol packet.
public sealed class SerialSessionService : ISerialSessionService
{
    private SerialPort? port;
    private readonly System.Text.Decoder decoder = System.Text.Encoding.UTF8.GetDecoder();
    private SerialSettings? settings;
    public bool IsConnected => port?.IsOpen == true;
    public string[] GetPorts() => SerialPort.GetPortNames().OrderBy(p => p.Length).ThenBy(p => p).ToArray();
    public void Configure(SerialSettings value) => settings = value;
    public void Connect(string name)
    {
        Disconnect();
        var s = settings ?? throw new InvalidOperationException("串口配置尚未设置");
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("没有可用串口，请连接设备后刷新");
        var candidate = new SerialPort(name, s.BaudRate, Enum.Parse<Parity>(s.Parity), s.DataBits,
            s.StopBits switch { "1" => StopBits.One, "1.5" => StopBits.OnePointFive, "2" => StopBits.Two, _ => throw new ArgumentException("停止位无效") })
        {
            Handshake = s.Handshake switch { "RTS/CTS" => Handshake.RequestToSend, "XON/XOFF" => Handshake.XOnXOff, _ => Handshake.None },
            DtrEnable = s.Dtr, ReadTimeout = 100, WriteTimeout = 500
        };
        try
        {
            if (s.Handshake != "RTS/CTS") candidate.RtsEnable = s.Rts;
            candidate.Open(); decoder.Reset(); port = candidate;
        }
        catch { candidate.Dispose(); throw; }
    }
    public TrafficFrame? Receive()
    {
        var p = port ?? throw new InvalidOperationException("串口未连接");
        var count = Math.Min(p.BytesToRead, 65536);
        if (count == 0) return null;
        var bytes = new byte[count]; var read = p.Read(bytes, 0, count);
        if (read == 0) return null;
        var chars = new char[System.Text.Encoding.UTF8.GetMaxCharCount(read)];
        var decoded = decoder.GetChars(bytes, 0, read, chars, 0, false);
        return new(DateTime.Now, "RX", bytes[..read], new string(chars, 0, decoded));
    }
    public TrafficFrame Send(byte[] bytes)
    {
        var p = port ?? throw new InvalidOperationException("串口未连接");
        p.Write(bytes, 0, bytes.Length);
        return new(DateTime.Now, "TX", bytes.ToArray());
    }
    public void Disconnect()
    {
        var previous = port; port = null;
        previous?.Dispose();
    }
}
