using System.Text;
using SerialLink.Core.Framing;
using SerialLink.Core.Models;
using SerialLink.Core.Parsing;
using SerialLink.Core.Services;
using SerialLink.Core.Storage;
using Xunit;

namespace SerialLink.Core.Tests;

public sealed class PayloadTests
{
    [Fact]
    public void Parse_HexWithWhitespaceAndEnding_ReturnsExpectedBytes()
    {
        var bytes = Payload.Parse("01\n03 00\t00", "HEX", "CRLF");
        Assert.Equal(new byte[] { 0x01, 0x03, 0x00, 0x00, 0x0D, 0x0A }, bytes);
    }

    [Fact]
    public void Parse_InvalidHex_ReportsExactCharacterIndex()
    {
        var ex = Assert.Throws<FormatException>(() => Payload.Parse("01 Z3", "HEX", "无"));
        Assert.Contains("第 4", ex.Message);
    }

    [Fact]
    public void Parse_OddHexLength_ThrowsFormatException()
    {
        var ex = Assert.Throws<FormatException>(() => Payload.Parse("ABC", "HEX", "无"));
        Assert.Contains("偶数", ex.Message);
    }

    [Fact]
    public void Parse_GbkText_UsesGbkCodePage()
    {
        var bytes = Payload.Parse("温度", "文本", "无", TextEncodings.Gbk);
        Assert.Equal(TextEncodings.Resolve(TextEncodings.Gbk).GetBytes("温度"), bytes);
    }

    [Fact]
    public void Parse_Utf8Text_WithLfEnding()
    {
        var bytes = Payload.Parse("温度", "文本", "LF", TextEncodings.Utf8);
        byte[] expected = [.. Encoding.UTF8.GetBytes("温度"), (byte)'\n'];
        Assert.Equal(expected, bytes);
    }
}

public sealed class FrameAssemblerTests
{
    [Fact]
    public void RawChunk_SplitsMultiByteUtf8AcrossReadsWithoutReplacementChar()
    {
        var assembler = new FrameAssembler { PacketMode = PacketModes.RawChunk, EncodingName = TextEncodings.Utf8 };
        var utf8 = Encoding.UTF8.GetBytes("温度"); // 6 bytes

        var first = assembler.Push(new DateTime(2026, 12, 11, 10, 0, 0), utf8.AsSpan(0, 2));
        var second = assembler.Push(new DateTime(2026, 12, 11, 10, 0, 0, 10), utf8.AsSpan(2, 4));

        Assert.Single(first);
        Assert.Single(second);
        Assert.Equal("温度", first[0].Text + second[0].Text);
        Assert.DoesNotContain("\uFFFD", first[0].Text + second[0].Text);
    }

    [Fact]
    public void IdleTimeout_MergesBurstWithinThresholdAndFlushesAfterTimeout()
    {
        var assembler = new FrameAssembler
        {
            PacketMode = PacketModes.IdleTimeout,
            IdleTimeoutMs = 20
        };
        var t0 = new DateTime(2026, 12, 11, 10, 0, 0);

        Assert.Empty(assembler.Push(t0, [0x01, 0x03]));
        Assert.Empty(assembler.Push(t0.AddMilliseconds(5), [0x04, 0x00]));
        Assert.Null(assembler.FlushIfIdle(t0.AddMilliseconds(15)));

        var flushed = assembler.FlushIfIdle(t0.AddMilliseconds(26));
        Assert.NotNull(flushed);
        Assert.Equal("01 03 04 00", flushed!.Hex);
    }

    [Fact]
    public void NewLine_SplitsFramesOnLf()
    {
        var assembler = new FrameAssembler { PacketMode = PacketModes.NewLine };
        var frames = assembler.Push(DateTime.Now, Encoding.ASCII.GetBytes("OK\nERR\nPART"));

        Assert.Equal(2, frames.Count);
        Assert.Equal("OK\n", frames[0].Text);
        Assert.Equal("ERR\n", frames[1].Text);
        Assert.True(assembler.HasPendingBytes);

        var tail = assembler.FlushAll();
        Assert.NotNull(tail);
        Assert.Equal("PART", tail!.Text);
    }
}

public sealed class SendSchedulerAndSettingsTests
{
    [Fact]
    public async Task SendScheduler_SerializesConcurrentCallsWithoutInterleaving()
    {
        var session = new MockSerialSessionService();
        session.Connect("COM3 · Demo sensor");
        using var scheduler = new SendScheduler(session);

        var t1 = scheduler.SendAsync([0x01, 0x02]);
        var t2 = scheduler.SendAsync([0x03, 0x04]);
        var results = await Task.WhenAll(t1, t2);

        Assert.Equal("01 02", results[0].Hex);
        Assert.Equal("03 04", results[1].Hex);
    }

    [Fact]
    public void SettingsStore_LoadsLegacyJsonWithoutNewFields()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"seriallink-test-{Guid.NewGuid():N}.json");
        try
        {
            const string legacyJson = """
                {
                  "Port": "COM3",
                  "BaudRate": "38400",
                  "DataBits": "8",
                  "StopBits": "1",
                  "Parity": "None",
                  "Handshake": "None",
                  "Dtr": false,
                  "Rts": false,
                  "HexDisplay": true,
                  "ShowTimestamp": true,
                  "Wrap": true,
                  "SendText": "CA FE",
                  "SendMode": "HEX",
                  "Ending": "无",
                  "Commands": [
                    { "Enabled": false, "Name": "旧格式指令", "Data": "CA FE" }
                  ]
                }
                """;
            File.WriteAllText(temp, legacyJson);
            var loaded = SettingsStore.Load(temp);
            Assert.NotNull(loaded);
            Assert.Equal("38400", loaded!.BaudRate);
            Assert.Single(loaded.Commands);
            Assert.Equal("HEX", loaded.Commands[0].Mode);
            Assert.Equal("无", loaded.Commands[0].Ending);
            Assert.Equal(100, loaded.Commands[0].DelayMs);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
