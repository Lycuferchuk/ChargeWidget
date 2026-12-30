namespace ChargeWidget.Tests;

/// Every packet in these tests is SYNTHETIC: written by hand from the protocol notes in Devices, with checksums
/// calculated separately. None was recorded from a real device. Put a recorded one in a test of its own
/// and name the device it came from.
static class Packet
{
    /// Bytes from hex, padded with zeros to the length of the report.
    public static byte[] Hex(string hex, int length = 0)
    {
        var bytes = Convert.FromHexString(hex.Replace(" ", ""));
        Array.Resize(ref bytes, Math.Max(length, bytes.Length));
        return bytes;
    }

    /// The same packet with some bits of one byte flipped.
    public static byte[] Damaged(byte[] packet, int index, byte bits = 0x01)
    {
        var copy = packet.ToArray();
        copy[index] ^= bits;
        return copy;
    }

    /// The same report cut short: feature reports keep their length, so the lost tail reads as zeros.
    public static byte[] CutTo(byte[] packet, int length)
    {
        var copy = packet.ToArray();
        Array.Clear(copy, length, copy.Length - length);
        return copy;
    }
}
