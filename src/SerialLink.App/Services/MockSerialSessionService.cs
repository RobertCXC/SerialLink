using System.Text;
namespace SerialLink.App.Services;

public sealed record TrafficFrame(DateTime Timestamp, string Direction, byte[] Bytes, string? DecodedText = null)
{
    public string Hex => BitConverter.ToString(Bytes).Replace('-', ' ');
    public string Text => DecodedText ?? Encoding.UTF8.GetString(Bytes);
}

public interface ISerialSessionService
{
    bool IsConnected { get; }
    string[] GetPorts();
    void Configure(SerialSettings settings) { }
    void Connect(string port);
    void Disconnect();
    TrafficFrame? Receive();
    TrafficFrame Send(byte[] bytes);
}

// 只模拟 UI 验证，不依赖 SerialPort，不触碰设备。
public sealed class MockSerialSessionService : ISerialSessionService
{
    private int sequence;
    public SerialSettings? LastSettings { get; private set; }
    public void Configure(SerialSettings settings) => LastSettings = settings;
    public bool IsConnected { get; private set; }
    public string[] GetPorts() => ["COM3 · Demo sensor", "COM7 · Demo controller"];
    public void Connect(string port)
    {
        if (!GetPorts().Contains(port)) throw new InvalidOperationException("请选择有效的模拟端口");
        IsConnected = true;
    }
    public void Disconnect() => IsConnected = false;
    public TrafficFrame Receive()
    {
        var n = sequence++;
        return new(new DateTime(2026, 10, 18, 10, 0, 0).AddMilliseconds(n * 50), "RX", [(byte)(n % 256), 3, 4, 0, 23, 0, 42]);
    }
    public TrafficFrame Send(byte[] bytes)
    {
        if (!IsConnected) throw new InvalidOperationException("模拟端口未连接");
        return new(DateTime.Now, "TX", bytes.ToArray());
    }
}

public static class Payload
{
    public static byte[] Parse(string text, string mode, string ending)
    {
        byte[] bytes;
        if (mode == "HEX")
        {
            for (int i = 0; i < text.Length; i++)
                if (!char.IsWhiteSpace(text[i]) && !Uri.IsHexDigit(text[i]))
                    throw new FormatException($"第 {i + 1} 个字符不是 HEX");
            var compact = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
            if (compact.Length % 2 != 0) throw new FormatException("HEX 位数必须为偶数");
            bytes = Convert.FromHexString(compact);
        }
        else bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length == 0) throw new FormatException("请输入发送内容");
        var suffix = ending switch { "CR" => "\r", "LF" => "\n", "CRLF" => "\r\n", _ => "" };
        return [.. bytes, .. Encoding.ASCII.GetBytes(suffix)];
    }
}
