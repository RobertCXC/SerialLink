using System.Text;
using SerialLink.Core.Models;
using SerialLink.Core.Parsing;

namespace SerialLink.Core.Framing;

/// <summary>
/// Assembles raw driver read chunks into logical frames according to the active packet mode,
/// while preserving stateful multi-byte character decoding across read boundaries.
/// </summary>
public sealed class FrameAssembler
{
    public const int MaxBufferedBytes = 65536;

    private readonly List<byte> buffer = [];
    private Decoder decoder;
    private string encodingName = TextEncodings.Utf8;
    private string packetMode = PacketModes.RawChunk;
    private int idleTimeoutMs = 20;
    private DateTime lastAppendTimestamp;

    public FrameAssembler()
    {
        decoder = TextEncodings.Resolve(encodingName).GetDecoder();
    }

    public string EncodingName
    {
        get => encodingName;
        set
        {
            var normalized = TextEncodings.All.Contains(value) ? value : TextEncodings.Utf8;
            if (encodingName == normalized) return;
            encodingName = normalized;
            decoder = TextEncodings.Resolve(encodingName).GetDecoder();
        }
    }

    public string PacketMode
    {
        get => packetMode;
        set => packetMode = PacketModes.All.Contains(value) ? value : PacketModes.RawChunk;
    }

    public int IdleTimeoutMs
    {
        get => idleTimeoutMs;
        set => idleTimeoutMs = Math.Clamp(value, 5, 5000);
    }

    public bool HasPendingBytes => buffer.Count > 0;

    public void Reset()
    {
        buffer.Clear();
        decoder.Reset();
    }

    public IReadOnlyList<TrafficFrame> Push(DateTime timestamp, ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return [];

        if (packetMode == PacketModes.RawChunk)
        {
            var flushed = FlushAll();
            var raw = bytes.ToArray();
            var frame = BuildRxFrame(timestamp, raw);
            return flushed == null ? [frame] : [flushed, frame];
        }

        if (packetMode == PacketModes.NewLine)
        {
            var frames = new List<TrafficFrame>();
            foreach (var b in bytes)
            {
                buffer.Add(b);
                lastAppendTimestamp = timestamp;
                if (b == (byte)'\n' || buffer.Count >= MaxBufferedBytes)
                {
                    frames.Add(DrainBufferAsFrame(timestamp));
                }
            }
            return frames;
        }

        // IdleTimeout mode
        var result = new List<TrafficFrame>();
        if (buffer.Count > 0 && (timestamp - lastAppendTimestamp).TotalMilliseconds >= idleTimeoutMs)
        {
            result.Add(DrainBufferAsFrame(lastAppendTimestamp));
        }

        // Append in bounded chunks so a burst larger than MaxBufferedBytes does not overflow memory.
        var offset = 0;
        while (offset < bytes.Length)
        {
            var remainingSpace = MaxBufferedBytes - buffer.Count;
            var take = Math.Min(remainingSpace, bytes.Length - offset);
            for (var i = 0; i < take; i++)
                buffer.Add(bytes[offset + i]);
            offset += take;
            lastAppendTimestamp = timestamp;
            if (buffer.Count >= MaxBufferedBytes)
            {
                result.Add(DrainBufferAsFrame(timestamp));
            }
        }
        return result;
    }

    public TrafficFrame? FlushIfIdle(DateTime now)
    {
        if (buffer.Count == 0 || packetMode != PacketModes.IdleTimeout) return null;
        if ((now - lastAppendTimestamp).TotalMilliseconds < idleTimeoutMs) return null;
        return DrainBufferAsFrame(lastAppendTimestamp);
    }

    public TrafficFrame? FlushAll()
    {
        if (buffer.Count == 0) return null;
        return DrainBufferAsFrame(lastAppendTimestamp == default ? DateTime.Now : lastAppendTimestamp);
    }

    public string DecodeChunk(byte[] bytes)
    {
        if (bytes.Length == 0) return "";
        var chars = new char[TextEncodings.Resolve(encodingName).GetMaxCharCount(bytes.Length)];
        var count = decoder.GetChars(bytes, 0, bytes.Length, chars, 0, flush: false);
        return new string(chars, 0, count);
    }

    private TrafficFrame DrainBufferAsFrame(DateTime timestamp)
    {
        var data = buffer.ToArray();
        buffer.Clear();
        return BuildRxFrame(timestamp, data);
    }

    private TrafficFrame BuildRxFrame(DateTime timestamp, byte[] raw)
        => new(timestamp, "RX", raw, DecodeChunk(raw));
}
