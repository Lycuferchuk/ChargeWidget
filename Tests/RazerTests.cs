using static ChargeWidget.Tests.Packet;

namespace ChargeWidget.Tests;

public class RazerTests
{
    const byte Transaction = 0x1F, BatteryLevel = 0x80, ChargingStatus = 0x84;

    // Synthetic. Report id, status "done", transaction, ..., data size, class, command, 0, value; the checksum is byte 89.
    static byte[] Reply(byte command, byte value, byte checksum)
    {
        var reply = Hex($"00 02 1F 0000 00 02 07 {command:X2} 00 {value:X2}", 91);
        reply[89] = checksum;
        return reply;
    }

    static readonly byte[] Level = Reply(BatteryLevel, 0xC8, 0x4D);

    [Fact]
    public void Reads_the_raw_level() => Assert.Equal((byte)200, Razer.Parse(Level, Transaction, BatteryLevel));

    [Theory]
    [InlineData(1, 0x80)]
    [InlineData(0, 0x81)]
    public void Reads_the_charging_status(byte value, byte checksum) =>
        Assert.Equal(value, Razer.Parse(Reply(ChargingStatus, value, checksum), Transaction, ChargingStatus));

    [Fact]
    public void Truncated_reply_is_rejected()
    {
        for (int length = 0; length < 90; length++) Assert.Null(Razer.Parse(CutTo(Level, length), Transaction, BatteryLevel));
    }

    [Fact]
    public void Damage_to_any_byte_of_the_message_is_noticed()
    {
        // Byte 0 is the report id and byte 90 is unused.
        for (int i = 1; i < 90; i++) Assert.Null(Razer.Parse(Damaged(Level, i), Transaction, BatteryLevel));
    }

    [Theory]
    [InlineData(0)] // new
    [InlineData(1)] // busy
    [InlineData(3)] // failed
    [InlineData(4)] // timeout
    [InlineData(5)] // not supported
    public void Only_a_finished_reply_counts(byte status)
    {
        var reply = Level.ToArray();
        reply[1] = status;
        Assert.Null(Razer.Parse(reply, Transaction, BatteryLevel));
    }

    [Fact]
    public void Reply_to_another_request_is_rejected()
    {
        Assert.Null(Razer.Parse(Level, 0x3F, BatteryLevel));
        Assert.Null(Razer.Parse(Level, Transaction, ChargingStatus));
    }

    [Fact]
    public void Request_has_the_expected_bytes()
    {
        var expected = Hex("00 00 1F 0000 00 02 07 80", 91);
        expected[89] = 0x85;
        Assert.Equal(expected, Razer.Request(Transaction, BatteryLevel));
    }

    [Theory]
    [InlineData(1, 1)] // never rounded down to 0
    [InlineData(128, 50)]
    [InlineData(200, 78)]
    [InlineData(255, 100)]
    public void Converts_the_level_to_percent(byte raw, int percent) => Assert.Equal(percent, Razer.Percent(raw));
}
