using static ChargeWidget.Tests.Packet;

namespace ChargeWidget.Tests;

public class MchoseTests
{
    // Synthetic. Report id, command, vendor 3837, 6 bytes not used here, flags, level, charging.
    static byte[] Reply(byte flags, byte level, byte charging) =>
        Hex($"11 06 3738 000000000000 {flags:X2} {level:X2} {charging:X2}", 65);

    /// The usual form on the wire: everything after the report id is inverted.
    static byte[] Inverted(byte[] reply) => [reply[0], .. reply.Skip(1).Select(b => (byte)~b)];

    [Theory]
    [InlineData(0x09, 87, 0, false, false)] // wireless and linked
    [InlineData(0x09, 87, 1, true, false)]
    [InlineData(0x02, 100, 1, true, true)]  // on a cable
    [InlineData(0x02, 1, 0, false, true)]
    public void Reads_plain_and_inverted_replies(byte flags, byte level, byte charging, bool isCharging, bool cable)
    {
        var reply = Reply(flags, level, charging);
        Assert.Equal((level, isCharging, cable), Mchose.Parse(reply));
        Assert.Equal((level, isCharging, cable), Mchose.Parse(Inverted(reply)));
    }

    [Fact]
    public void Receiver_without_a_linked_mouse_gives_nothing() => Assert.Null(Mchose.Parse(Inverted(Reply(0x01, 87, 0))));

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(255)]
    public void Impossible_level_is_rejected(byte level) => Assert.Null(Mchose.Parse(Inverted(Reply(0x09, level, 0))));

    [Fact]
    public void Reply_cut_before_the_level_is_rejected()
    {
        // The protocol has no checksum, so a cut after the level (byte 11) cannot be noticed.
        for (int length = 0; length <= 11; length++)
        {
            Assert.Null(Mchose.Parse(CutTo(Reply(0x09, 87, 1), length)));
            Assert.Null(Mchose.Parse(CutTo(Inverted(Reply(0x09, 87, 1)), length)));
        }
    }

    [Theory]
    [InlineData(1)] // command
    [InlineData(2)] // vendor id
    [InlineData(3)]
    public void Damaged_header_is_rejected(int index)
    {
        Assert.Null(Mchose.Parse(Damaged(Reply(0x09, 87, 0), index)));
        Assert.Null(Mchose.Parse(Damaged(Inverted(Reply(0x09, 87, 0)), index)));
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0xFF)]
    public void Blank_report_is_rejected(byte fill) => Assert.Null(Mchose.Parse([0x11, .. Enumerable.Repeat(fill, 64)]));
}
