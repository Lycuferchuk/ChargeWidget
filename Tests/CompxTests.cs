using static ChargeWidget.Tests.Packet;

namespace ChargeWidget.Tests;

public class CompxTests
{
    // Synthetic keyboard reply: level in byte 5, charging in the high half of byte 6, sum of the rest in byte 19.
    static readonly byte[] Keyboard = Hex("13 4A 00 00 01 57 00 000000000000000000000000 B5");

    // Synthetic mouse reply: payload length in byte 5, level 87%, charging; all bytes add up to 0x55.
    static readonly byte[] Mouse = Hex("08 04 00 0000 02 57 01 0000000000000000 EF");

    [Fact]
    public void Reads_a_keyboard_reply()
    {
        Assert.True(Compx.IsKeyboardReply(Keyboard));
        Assert.Equal((87, false), Compx.ParseKeyboard(Keyboard));
    }

    [Fact]
    public void Reads_a_charging_keyboard()
    {
        var reply = Hex("13 4A 00 00 01 57 10 000000000000000000000000 C5"); // synthetic
        Assert.True(Compx.IsKeyboardReply(reply));
        Assert.Equal((87, true), Compx.ParseKeyboard(reply));
    }

    [Fact]
    public void Accepts_a_keyboard_reply_with_the_high_bit_of_the_command_set() => // synthetic
        Assert.True(Compx.IsKeyboardReply(Hex("13 CA 00 00 01 57 00 000000000000000000000000 35")));

    [Fact]
    public void Accepts_an_empty_checksum_only_in_the_form_MCHOSE_sends() // synthetic
    {
        Assert.True(Compx.IsKeyboardReply(Hex("13 4A 01 00 01 57", 20)));
        Assert.False(Compx.IsKeyboardReply(Hex("13 4A 00 00 01 57", 20)));
        Assert.False(Compx.IsKeyboardReply(Hex("13 4A 01 01 01 57", 20)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Impossible_keyboard_level_is_rejected(byte level) =>
        Assert.Null(Compx.ParseKeyboard(Hex($"13 4A 00 00 01 {level:X2}", 20)));

    [Fact]
    public void Echo_of_the_keyboard_request_is_not_a_reply() =>
        Assert.False(Compx.IsKeyboardReply(Hex("13 4A 00 00 000000000000000000000000000000 5D")));

    [Fact]
    public void Truncated_or_damaged_keyboard_reply_is_rejected()
    {
        for (int length = 0; length < Keyboard.Length; length++)
        {
            Assert.False(Compx.IsKeyboardReply(Keyboard[..length]));
            Assert.False(Compx.IsKeyboardReply(CutTo(Keyboard, length)));
            Assert.False(Compx.IsKeyboardReply(Damaged(Keyboard, length)));
        }
        Assert.False(Compx.IsKeyboardReply([.. Keyboard, 0]));
    }

    [Fact]
    public void Accepts_a_mouse_reply() => Assert.True(Compx.IsMouseReply(Mouse));

    [Fact]
    public void Truncated_or_damaged_mouse_reply_is_rejected()
    {
        for (int length = 0; length < Mouse.Length; length++)
        {
            Assert.False(Compx.IsMouseReply(Mouse[..length]));
            Assert.False(Compx.IsMouseReply(CutTo(Mouse, length)));
            Assert.False(Compx.IsMouseReply(Damaged(Mouse, length)));
        }
        Assert.False(Compx.IsMouseReply([.. Mouse, 0]));
    }

    [Theory] // synthetic, all with a correct checksum
    [InlineData("08 04 00 0000 02 00 01 0000000000000000 46")] // level 0
    [InlineData("08 04 00 0000 02 65 01 0000000000000000 E1")] // level 101
    [InlineData("08 04 01 0000 02 57 01 0000000000000000 EE")] // error status
    [InlineData("08 03 00 0000 02 57 01 0000000000000000 F0")] // another command
    public void Unusable_mouse_reply_is_rejected(string hex) => Assert.False(Compx.IsMouseReply(Hex(hex)));

    [Fact]
    public void Mouse_request_has_the_expected_bytes_and_its_echo_is_not_a_reply()
    {
        Assert.Equal(Hex("08 04 0000000000000000000000000000 49"), Compx.MouseQuery());
        Assert.False(Compx.IsMouseReply(Compx.MouseQuery()));
    }
}
