using System.Runtime.InteropServices;

namespace ChargeWidget;

/// A bitmap with an alpha channel selected into a memory device context, for the GDI calls that need one.
sealed class BitmapDC : IDisposable
{
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int op);

    readonly IntPtr _bitmap, _previous;
    readonly Size _size;
    public IntPtr Handle { get; }

    public BitmapDC(Bitmap bitmap)
    {
        _size = bitmap.Size;
        _bitmap = bitmap.GetHbitmap(Color.FromArgb(0));
        Handle = CreateCompatibleDC(0);
        _previous = SelectObject(Handle, _bitmap);
    }

    public void CopyTo(Graphics target)
    {
        var dc = target.GetHdc();
        BitBlt(dc, 0, 0, _size.Width, _size.Height, Handle, 0, 0, 0xCC0020);
        target.ReleaseHdc(dc);
    }

    public void Dispose()
    {
        SelectObject(Handle, _previous);
        DeleteDC(Handle);
        DeleteObject(_bitmap);
    }
}
