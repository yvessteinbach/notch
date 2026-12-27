using Avalonia;
using Avalonia.Media.Imaging;

namespace Notch;

internal static class Pixels
{
    static readonly Avalonia.Platform.PixelFormat Format = Avalonia.Platform.PixelFormat.Bgra8888;

    /// <summary>Copy without transparency, independent of the original.</summary>
    public static WriteableBitmap Solid(Bitmap from)
    {
        var data = Of(from);
        for (var i = 3; i < data.Length; i += 4)
            data[i] = 255;
        return Make(data, from.PixelSize, Avalonia.Platform.AlphaFormat.Opaque);
    }

    public static unsafe WriteableBitmap Make(byte[] bgra, PixelSize size, Avalonia.Platform.AlphaFormat alpha)
    {
        fixed (byte* p = bgra)
            return new(Format, alpha, (IntPtr)p, size, new Vector(96, 96), size.Width * 4);
    }

    /// <summary>All pixels as BGRA.</summary>
    public static unsafe byte[] Of(Bitmap from)
    {
        var (w, h) = (from.PixelSize.Width, from.PixelSize.Height);
        using var copy = new WriteableBitmap(
            from.PixelSize,
            new Vector(96, 96),
            Format,
            from.AlphaFormat ?? Avalonia.Platform.AlphaFormat.Premul
        );
        var data = new byte[w * h * 4];
        using var fb = copy.Lock();
        from.CopyPixels(fb);
        for (var y = 0; y < h; y++)
            new ReadOnlySpan<byte>((byte*)fb.Address + y * fb.RowBytes, w * 4).CopyTo(data.AsSpan(y * w * 4));
        return data;
    }
}
