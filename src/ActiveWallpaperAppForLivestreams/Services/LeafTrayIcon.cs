using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Tray glyph inspired by the leaf emoji: one green blade, tip toward the upper right, stem at the lower left.
/// The bitmap is drawn at the taskbar's physical slot size so Windows does not scale a 16px icon up.
/// </summary>
internal static class LeafTrayIcon
{
    internal const int MaxTrayPixels = 256;

    public static Icon CreateForTray() => Create(CurrentTraySlotPixels());

    internal static Icon Create(int pixels)
    {
        pixels = ClampPixels(pixels);
        using var bitmap = Render(pixels);
        var bytes = EncodeIcon(bitmap);
        using var stream = new MemoryStream(bytes, writable: false);
        using var loaded = new Icon(stream, pixels, pixels);
        return (Icon)loaded.Clone();
    }

    internal static Bitmap Render(int pixels)
    {
        pixels = ClampPixels(pixels);
        var bitmap = new Bitmap(pixels, pixels, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.Clear(Color.Transparent);
        DrawLeaf(graphics, pixels);
        return bitmap;
    }

    /// <summary>16px at 96 DPI, scaled and rounded. 150% is 24, 200% is 32.</summary>
    internal static int SlotPixelsForDpi(int dpi)
    {
        if (dpi < 96)
        {
            dpi = 96;
        }

        var slot = (int)Math.Round(16.0 * dpi / 96.0);
        return ClampPixels(slot);
    }

    internal static int CurrentTraySlotPixels()
    {
        try
        {
            var dpi = PrimaryMonitorDpi();
            var slot = GetSystemMetricsForDpi(SmCxSmIcon, dpi);
            if (slot >= 16)
            {
                return ClampPixels(slot);
            }

            return SlotPixelsForDpi((int)dpi);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 32;
        }
    }

    private static void DrawLeaf(Graphics graphics, int pixels)
    {
        var scale = (float)pixels;
        PointF At(float x, float y) => new(x * scale, y * scale);

        // Closed curve in the order the eye follows the emoji blade.
        PointF[] outline =
        [
            At(0.78f, 0.13f),
            At(0.94f, 0.28f),
            At(0.90f, 0.50f),
            At(0.70f, 0.68f),
            At(0.50f, 0.76f),
            At(0.20f, 0.90f),
            At(0.34f, 0.66f),
            At(0.24f, 0.44f),
            At(0.40f, 0.24f),
            At(0.58f, 0.14f)
        ];

        using var blade = new GraphicsPath();
        blade.AddClosedCurve(outline, 0.62f);
        var bounds = blade.GetBounds();
        using var fill = new LinearGradientBrush(
            new PointF(bounds.Left, bounds.Bottom),
            new PointF(bounds.Right, bounds.Top),
            Color.FromArgb(255, 54, 138, 40),
            Color.FromArgb(255, 186, 224, 98));
        graphics.FillPath(fill, blade);

        var edgeWidth = Math.Max(1f, pixels / 28f);
        using var edge = new Pen(Color.FromArgb(255, 36, 102, 30), edgeWidth)
        {
            LineJoin = LineJoin.Round
        };
        graphics.DrawPath(edge, blade);

        using var vein = new Pen(Color.FromArgb(220, 34, 96, 28), Math.Max(1f, pixels * 0.04f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        graphics.DrawBezier(vein, At(0.30f, 0.80f), At(0.44f, 0.56f), At(0.58f, 0.34f), At(0.74f, 0.18f));
    }

    private static int ClampPixels(int pixels)
    {
        if (pixels < 16)
        {
            return 16;
        }

        return pixels > MaxTrayPixels ? MaxTrayPixels : pixels;
    }

    private static uint PrimaryMonitorDpi()
    {
        var screen = Screen.PrimaryScreen;
        var origin = screen?.Bounds ?? Rectangle.Empty;
        var monitor = MonitorFromPoint(new POINT { X = origin.X + 1, Y = origin.Y + 1 }, MonitorDefaultToPrimary);
        if (monitor != IntPtr.Zero
            && GetDpiForMonitor(monitor, MdEffectiveDpi, out var dpiX, out _) == 0
            && dpiX >= 96)
        {
            return dpiX;
        }

        return 96;
    }

    /// <summary>Vista-style icon: one 32-bit image with a real alpha channel, which GetHicon would drop.</summary>
    private static byte[] EncodeIcon(Bitmap bitmap)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        var xorStride = width * 4;
        var andStride = ((width + 31) / 32) * 4;
        var xorSize = xorStride * height;
        var andSize = andStride * height;
        var imageSize = 40 + xorSize + andSize;

        using var stream = new MemoryStream(6 + 16 + imageSize);
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((byte)(width >= 256 ? 0 : width));
        writer.Write((byte)(height >= 256 ? 0 : height));
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(imageSize);
        writer.Write(6 + 16);

        writer.Write(40);
        writer.Write(width);
        writer.Write(height * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(xorSize + andSize);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        var rect = new Rectangle(0, 0, width, height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[xorStride];
            for (var y = height - 1; y >= 0; y--)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, xorStride);
                writer.Write(row);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        writer.Write(new byte[andSize]);
        writer.Flush();
        return stream.ToArray();
    }

    private const int SmCxSmIcon = 49;
    private const int MdEffectiveDpi = 0;
    private const uint MonitorDefaultToPrimary = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
}
