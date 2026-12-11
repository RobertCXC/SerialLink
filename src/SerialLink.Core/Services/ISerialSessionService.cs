using System.Collections.Concurrent;
using SerialLink.Core.Models;
using SerialLink.Core.Parsing;

namespace SerialLink.Core.Services;

public interface ISerialSessionService
{
    bool IsConnected { get; }
    long DroppedRxChunks { get; }
    event Action<Exception>? Faulted;

    IReadOnlyList<PortInfo> GetPorts();
    void Configure(SerialSettings settings);
    void Connect(string portName);
    void Disconnect();
    int DrainReceived(List<RawRxChunk> destination, int maxItems = 256);
    Task<TrafficFrame> SendAsync(byte[] bytes, CancellationToken cancellationToken = default);
}

/// <summary>
/// Serializes all outbound writes so manual sends, periodic timers, and command sequences never interleave bytes.
/// </summary>
public sealed class SendScheduler(ISerialSessionService session) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<TrafficFrame> SendAsync(byte[] bytes, string encodingName = TextEncodings.Utf8, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var sent = await session.SendAsync(bytes, cancellationToken).ConfigureAwait(false);
            var text = TextEncodings.Resolve(encodingName).GetString(sent.Bytes);
            return sent with { DecodedText = text };
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose() => gate.Dispose();
}

/// <summary>
/// Deterministic in-memory mock service for UI regression and unit tests. Never touches hardware ports.
/// </summary>
public sealed class MockSerialSessionService : ISerialSessionService
{
    private readonly ConcurrentQueue<RawRxChunk> rxQueue = new();
    private int sequence;

    public SerialSettings? LastSettings { get; private set; }
    public bool IsConnected { get; private set; }
    public long DroppedRxChunks { get; private set; }
    public event Action<Exception>? Faulted;

    public void Configure(SerialSettings settings) => LastSettings = settings;

    public IReadOnlyList<PortInfo> GetPorts() =>
    [
        new("COM3 · Demo sensor", "COM3 · Demo sensor"),
        new("COM7 · Demo controller", "COM7 · Demo controller")
    ];

    public void Connect(string portName)
    {
        if (!GetPorts().Any(p => p.PortName == portName))
            throw new InvalidOperationException("请选择有效的模拟端口");
        IsConnected = true;
    }

    public void Disconnect() => IsConnected = false;

    public void EnqueueIncoming(byte[] bytes, DateTime? timestamp = null)
        => rxQueue.Enqueue(new(timestamp ?? DateTime.Now, bytes.ToArray()));

    public TrafficFrame NextMockFrame()
    {
        var n = sequence++;
        return new(new DateTime(2026, 10, 18, 10, 0, 0).AddMilliseconds(n * 50), "RX", [(byte)(n % 256), 3, 4, 0, 23, 0, 42]);
    }

    public int DrainReceived(List<RawRxChunk> destination, int maxItems = 256)
    {
        var count = 0;
        while (count < maxItems && rxQueue.TryDequeue(out var chunk))
        {
            destination.Add(chunk);
            count++;
        }
        return count;
    }

    public Task<TrafficFrame> SendAsync(byte[] bytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsConnected) throw new InvalidOperationException("模拟端口未连接");
        return Task.FromResult(new TrafficFrame(DateTime.Now, "TX", bytes.ToArray()));
    }

    public void SimulateFault(string message = "模拟设备连接异常断开")
    {
        IsConnected = false;
        Faulted?.Invoke(new IOException(message));
    }
}
