using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace ChargeWidget;

/// Samsung Galaxy Buds. Their Battery Service is on Bluetooth LE, which stays off while they play over classic
/// Bluetooth, so the level comes from Samsung's own serial channel. The buds send their status right after connecting.
/// Message: 0xFD, 2 bytes with the size in the low 10 bits, id, payload, CRC-16 of id and payload, 0xDD.
static class GalaxyBuds
{
    static readonly Guid Channel = new("2e73a4ad-332d-41fc-90e2-16bef06523f2");
    const byte Start = 0xFD, End = 0xDD, Status = 0x61;

    /// Null when these are not Galaxy Buds or they did not answer.
    public static async Task<EarbudLevels?> ReadAsync(BluetoothDevice device)
    {
        var found = await device.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(Channel), BluetoothCacheMode.Cached);
        if (found.Services.Count == 0) return null;
        using var service = found.Services[0];
        using var socket = new StreamSocket();
        await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
            SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        return await WaitForStatusAsync(socket.InputStream.AsStreamForRead(0)).WaitAsync(TimeSpan.FromSeconds(3));
    }

    static async Task<EarbudLevels?> WaitForStatusAsync(Stream input)
    {
        var received = new List<byte>();
        var buffer = new byte[1024];
        while (received.Count < 16 * 1024)
        {
            int n = await input.ReadAsync(buffer);
            if (n == 0) break;
            received.AddRange(buffer.AsSpan(0, n));
            Log.Write("BUDS " + Convert.ToHexString(buffer, 0, n));
            if (Parse([.. received]) is { } levels) return levels;
        }
        return null;
    }

    /// Finds a complete status message anywhere in the data; null when there is none yet.
    internal static EarbudLevels? Parse(byte[] data)
    {
        for (int i = 0; i + 4 < data.Length; i++)
        {
            if (data[i] != Start || data[i + 3] != Status) continue;
            int size = (data[i + 1] | data[i + 2] << 8) & 0x3FF, end = i + 3 + size; // size covers id, payload and CRC
            if (size < 11 || end >= data.Length || data[end] != End) continue;
            if (Crc(data.AsSpan(i + 3, size - 2)) != (data[end - 2] | data[end - 1] << 8)) continue;
            // Payload: revision, earbud type, left, right, 3 other bytes, case. 0 = absent; the case is known
            // only through an earbud that lies in it.
            return new(Level(data[i + 6]), Level(data[i + 7]), Level(data[i + 11]));
        }
        return null;
    }

    static int? Level(byte value) => value is > 0 and <= 100 ? value : null;

    /// CRC-16/XMODEM.
    static int Crc(ReadOnlySpan<byte> data)
    {
        int crc = 0;
        foreach (byte b in data)
        {
            crc ^= b << 8;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 0x8000) != 0 ? crc << 1 ^ 0x1021 : crc << 1;
            crc &= 0xFFFF;
        }
        return crc;
    }
}
