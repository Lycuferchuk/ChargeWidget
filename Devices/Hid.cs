using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ChargeWidget;

/// Copy tells identical devices apart: "" for the first of a model, then "-2", "-3".
record HidDevice(string Path, ushort Vid, ushort Pid, ushort UsagePage, ushort Usage, int OutputLength, int FeatureLength, string Product, string Copy = "");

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
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out int node, string id, int flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out int parent, int node, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_IDW(int node, [Out] char[] buffer, int length, int flags);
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
        foreach (var path in Paths())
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
        return NumberCopies(list, d => UsbDevice(d.Path));
    }

    /// Interface paths of all connected HID collections.
    public static string[] Paths()
    {
        HidD_GetHidGuid(out var guid);
        if (CM_Get_Device_Interface_List_SizeW(out int length, ref guid, null, 0) != 0) return [];
        var buffer = new char[length];
        if (CM_Get_Device_Interface_ListW(ref guid, null, buffer, length, 0) != 0) return [];
        return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    internal static List<HidDevice> NumberCopies(List<HidDevice> list, Func<HidDevice, string> physical)
    {
        var result = new List<HidDevice>();
        foreach (var model in list.GroupBy(d => (d.Vid, d.Pid)))
        {
            int number = 0;
            foreach (var device in model.GroupBy(physical).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                number++;
                result.AddRange(device.Select(d => d with { Copy = number == 1 ? "" : "-" + number }));
            }
        }
        return result;
    }

    /// Id of the USB device behind a collection: its topmost ancestor with the same vendor and product.
    /// Serial numbers are no help, because many receivers of one model share the same one.
    static string UsbDevice(string path)
    {
        var parts = path.Split('#');
        if (parts.Length < 3) return path;
        var id = $"HID\\{parts[1]}\\{parts[2]}";
        if (CM_Locate_DevNodeW(out int node, id, 0) != 0) return path;
        var model = parts[1].Split('&') is [var vid, var pid, ..] ? vid + "&" + pid : parts[1];
        while (CM_Get_Parent(out int parent, node, 0) == 0)
        {
            var buffer = new char[201];
            if (CM_Get_Device_IDW(parent, buffer, buffer.Length, 0) != 0) break;
            var above = new string(buffer).Split('\0')[0];
            if (!above.Contains(model, StringComparison.OrdinalIgnoreCase)) break;
            (id, node) = (above, parent);
        }
        return id;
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

    public async Task WriteAsync(byte[] report)
    {
        using var limit = new CancellationTokenSource(1000);
        try { await _stream.WriteAsync(report, limit.Token); }
        catch (OperationCanceledException) { throw new TimeoutException("The device did not accept a report"); }
    }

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
