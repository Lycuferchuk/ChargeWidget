using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ChargeWidget;

record HidDevice(string Path, ushort Vid, ushort Pid, ushort UsagePage, ushort Usage, int OutputLength, int FeatureLength, string Product);

static class Hid
{
    [StructLayout(LayoutKind.Sequential)] struct Attributes { public int Size; public ushort Vid, Pid, Version; }

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes a);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, [Out] ushort[] caps);
    [DllImport("hid.dll")] static extern bool HidD_GetProductString(SafeFileHandle h, byte[] buffer, int length);
    [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buffer, int length);
    [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buffer, int length);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid guid, string? id, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string? id, [Out] char[] buffer, int length, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, int share, IntPtr security, int disposition, uint flags, IntPtr template);

    public static SafeFileHandle Open(string path) => CreateFileW(path, 0xC0000000, 3, 0, 3, 0x40000000, 0);
    /// Without access rights: enough for feature reports, and the only way into collections Windows keeps to itself.
    public static SafeFileHandle OpenShared(string path) => CreateFileW(path, 0, 3, 0, 3, 0, 0);
    public static bool SetFeature(SafeFileHandle h, byte[] b) => HidD_SetFeature(h, b, b.Length);
    public static bool GetFeature(SafeFileHandle h, byte[] b) => HidD_GetFeature(h, b, b.Length);

    /// Opens only devices whose path contains one of the given vendor ids, e.g. "vid_3837".
    public static List<HidDevice> Enumerate(params string[] vendors)
    {
        var list = new List<HidDevice>();
        HidD_GetHidGuid(out var guid);
        if (CM_Get_Device_Interface_List_SizeW(out int length, ref guid, null, 0) != 0) return list;
        var buffer = new char[length];
        if (CM_Get_Device_Interface_ListW(ref guid, null, buffer, length, 0) != 0) return list;
        foreach (var path in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!vendors.Any(v => path.Contains(v, StringComparison.OrdinalIgnoreCase))) continue;
            using var h = OpenShared(path);
            var attr = new Attributes { Size = Marshal.SizeOf<Attributes>() };
            if (h.IsInvalid || !HidD_GetAttributes(h, ref attr) || !HidD_GetPreparsedData(h, out var data)) continue;
            var caps = new ushort[32];
            HidP_GetCaps(data, caps);
            HidD_FreePreparsedData(data);
            var name = new byte[256];
            HidD_GetProductString(h, name, name.Length);
            list.Add(new(path, attr.Vid, attr.Pid, caps[1], caps[0], caps[3], caps[4], Encoding.Unicode.GetString(name).Split('\0')[0]));
        }
        return list;
    }
}

/// Request and reply over the input and output reports of one HID collection.
sealed class HidChannel : IDisposable
{
    readonly FileStream _stream;
    HidChannel(SafeFileHandle handle) => _stream = new FileStream(handle, FileAccess.ReadWrite, 0, true);

    public static HidChannel? Open(string path)
    {
        var handle = Hid.Open(path);
        if (!handle.IsInvalid) return new(handle);
        handle.Dispose();
        return null;
    }

    public ValueTask WriteAsync(byte[] report) => _stream.WriteAsync(report);

    /// Reads reports until one is accepted; null after the timeout, which is how a sleeping device looks.
    public async Task<byte[]?> ReadAsync(Func<byte[], bool> accept, int timeout)
    {
        using var limit = new CancellationTokenSource(timeout);
        var buffer = new byte[64];
        try
        {
            while (true)
            {
                int n = await _stream.ReadAsync(buffer, limit.Token);
                var report = buffer[..n];
                Log.Write("HID " + Convert.ToHexString(report));
                if (accept(report)) return report;
            }
        }
        catch (OperationCanceledException) { return null; }
    }

    public async Task<byte[]?> AskAsync(byte[] report, Func<byte[], bool> accept, int timeout)
    {
        await WriteAsync(report);
        return await ReadAsync(accept, timeout);
    }

    public void Dispose() => _stream.Dispose();
}
