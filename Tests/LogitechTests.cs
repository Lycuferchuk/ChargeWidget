using static ChargeWidget.Tests.Packet;

namespace ChargeWidget.Tests;

public class LogitechTests
{
    const byte Device = 1, Feature = 6, Address = 0x19;

    // Synthetic: a reply and an error for the request to device 1, feature 6, function 1, caller 9.
    static readonly byte[] Reply = Hex("11 01 06 19 57 08 01", 20);
    static readonly byte[] Error = Hex("11 01 FF 06 19 02", 20);

    [Fact]
    public void Recognizes_the_reply_and_the_error_for_its_request()
    {
        Assert.True(Logitech.IsReply(Reply, Device, Feature, Address));
        Assert.False(Logitech.IsError(Reply, Device, Feature, Address));
        Assert.True(Logitech.IsError(Error, Device, Feature, Address));
        Assert.False(Logitech.IsReply(Error, Device, Feature, Address));
    }

    [Fact]
    public void Truncated_report_is_neither_a_reply_nor_an_error()
    {
        for (int length = 0; length < 20; length++)
        {
            Assert.False(Logitech.IsReply(Reply[..length], Device, Feature, Address));
            Assert.False(Logitech.IsError(Error[..length], Device, Feature, Address));
        }
    }

    [Fact]
    public void Damaged_header_does_not_match()
    {
        for (int i = 0; i < 4; i++) Assert.False(Logitech.IsReply(Damaged(Reply, i), Device, Feature, Address));
        for (int i = 0; i < 5; i++) Assert.False(Logitech.IsError(Damaged(Error, i), Device, Feature, Address));
    }

    [Fact]
    public void Request_has_the_expected_bytes() =>
        Assert.Equal(Hex("11 01 00 09 1004", 20), Logitech.Request(1, 0, 0x09, 0x10, 0x04));

    // The parameters below are synthetic too: the 16 bytes that follow the header of a reply.

    [Theory] // level, rough level bits, status
    [InlineData("57 04 00", 87, false, false)]
    [InlineData("57 04 01", 87, true, false)]
    [InlineData("57 04 02", 87, true, false)]
    [InlineData("64 08 03", 100, false, true)] // full
    [InlineData("62 08 03", 100, false, true)]
    [InlineData("00 08 01", 99, true, false)]  // roughly full, not finished yet
    [InlineData("00 08 03", 100, false, true)]
    [InlineData("00 08 00", 100, false, false)] // only the rough level is known
    [InlineData("00 04 00", 50, false, false)]
    [InlineData("00 02 00", 20, false, false)]
    [InlineData("00 01 00", 5, false, false)]
    [InlineData("00 00 00", null, false, false)]
    [InlineData("65 00 00", null, false, false)] // 101
    [InlineData("FF 00 01", null, true, false)]
    public void Reads_the_unified_battery(string parameters, int? level, bool charging, bool complete) =>
        Assert.Equal((level, charging, complete), Logitech.ParseUnified(Hex(parameters, 16)));

    [Theory] // level, next level, status
    [InlineData("57 50 00", 87, false, false)]
    [InlineData("57 50 01", 87, true, false)]
    [InlineData("57 50 02", 87, true, false)]
    [InlineData("64 50 03", 100, false, true)] // full
    [InlineData("00 00 03", 100, false, true)] // the level is missing on a cable
    [InlineData("57 50 04", 87, true, false)]
    [InlineData("57 50 05", 87, false, false)]  // wrong battery
    [InlineData("00 00 01", null, true, false)] // unknown while charging
    [InlineData("65 00 00", null, false, false)] // 101
    public void Reads_the_level_status(string parameters, int? level, bool charging, bool complete) =>
        Assert.Equal((level, charging, complete), Logitech.ParseLevelStatus(Hex(parameters, 16)));

    [Theory] // 2 bytes with millivolts, flags
    [InlineData("0BB7 00", null, false, false)] // 2999 mV
    [InlineData("0BB8 00", 1, false, false)]    // 3000
    [InlineData("0DAC 00", 1, false, false)]    // 3500
    [InlineData("0E74 00", 20, false, false)]   // 3700
    [InlineData("0EA6 00", 35, false, false)]   // 3750, halfway between two points of the curve
    [InlineData("0ED8 00", 50, false, false)]   // 3800
    [InlineData("0F6E 00", 75, false, false)]   // 3950
    [InlineData("1054 00", 100, false, false)]  // 4180
    [InlineData("1194 00", 100, false, false)]  // 4500
    [InlineData("1195 00", null, false, false)] // 4501
    [InlineData("0ED8 80", null, true, false)]  // charging
    [InlineData("1054 81", 100, false, true)]   // on a cable, full
    [InlineData("1036 81", 100, false, true)]   // 4150 mV
    [InlineData("0000 00", null, false, false)] // nothing but zeros
    public void Reads_the_voltage(string parameters, int? level, bool charging, bool complete) =>
        Assert.Equal((level, charging, complete), Logitech.ParseVoltage(Hex(parameters, 16)));

    [Fact]
    public void No_reply_gives_nothing()
    {
        Assert.Null(Logitech.ParseUnified(null));
        Assert.Null(Logitech.ParseLevelStatus(null));
        Assert.Null(Logitech.ParseVoltage(null));
    }
}
