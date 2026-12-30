using static ChargeWidget.Tests.Packet;

namespace ChargeWidget.Tests;

public class GalaxyBudsTests
{
    // Synthetic. Left 87%, right 85%, case 64%.
    static readonly byte[] Status = Hex("FD 0B00 61 02 01 57 55 01 00 11 40 43A4 DD");

    [Fact]
    public void Reads_both_earbuds_and_the_case() => Assert.Equal(new EarbudLevels(87, 85, 64), GalaxyBuds.Parse(Status));

    [Fact]
    public void Levels_outside_1_to_100_are_unknown() => // synthetic: left 0, right 85, case 101
        Assert.Equal(new EarbudLevels(null, 85, null), GalaxyBuds.Parse(Hex("FD 0B00 61 02 01 00 55 01 00 01 65 226B DD")));

    [Fact]
    public void Accepts_a_longer_payload() => // synthetic: 12 more bytes after the case level
        Assert.Equal(new EarbudLevels(55, 56, 57),
            GalaxyBuds.Parse(Hex("FD 1700 61 02 01 37 38 01 00 11 39 0102030405060708090A0B0C 22C0 DD")));

    [Fact]
    public void Finds_the_status_among_other_data() =>
        Assert.Equal(new EarbudLevels(87, 85, 64), GalaxyBuds.Parse([0x00, 0xFD, 0xFD, 0x03, 0x00, 0x61, .. Status, 0xFD]));

    [Fact]
    public void Skips_a_damaged_status_before_a_good_one() =>
        Assert.Equal(new EarbudLevels(87, 85, 64), GalaxyBuds.Parse([.. Damaged(Status, 6), .. Status]));

    [Fact]
    public void Incomplete_message_gives_nothing_yet()
    {
        for (int length = 0; length < Status.Length; length++) Assert.Null(GalaxyBuds.Parse(Status[..length]));
    }

    [Fact]
    public void Damage_to_any_byte_is_noticed()
    {
        for (int i = 0; i < Status.Length; i++) Assert.Null(GalaxyBuds.Parse(Damaged(Status, i)));
    }

    [Theory] // synthetic, both with a correct CRC
    [InlineData("FD 0B00 60 02 01 57 55 01 00 11 40 604F DD")] // another message id
    [InlineData("FD 0A00 61 02 01 57 55 01 00 11 9061 DD")]    // payload ends before the case level
    public void Rejects_other_messages(string hex) => Assert.Null(GalaxyBuds.Parse(Hex(hex)));
}
