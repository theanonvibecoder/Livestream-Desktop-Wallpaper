using ActiveWallpaperAppForLivestreams.Services;
using Xunit;

namespace ActiveWallpaperAppForLivestreams.Tests;

public class LeafTrayIconTests
{
    [Theory]
    [InlineData(96, 16)]
    [InlineData(120, 20)]
    [InlineData(144, 24)]
    [InlineData(192, 32)]
    [InlineData(288, 48)]
    public void SlotPixelsForDpi_MatchesTheTraySlot(int dpi, int expected)
    {
        Assert.Equal(expected, LeafTrayIcon.SlotPixelsForDpi(dpi));
    }

    [Fact]
    public void Render_IsATransparentGreenLeafAtTheRequestedSize()
    {
        using var small = LeafTrayIcon.Render(16);
        using var large = LeafTrayIcon.Render(256);
        Assert.Equal(16, small.Width);
        Assert.Equal(256, large.Width);
        Assert.Equal(0, small.GetPixel(0, 0).A);
        Assert.True(CountLeafPixels(small) > 20, "16px leaf should still read as green.");
        Assert.True(CountLeafPixels(large) > CountLeafPixels(small));
    }

    [Fact]
    public void Create_KeepsAlphaAtTheTraySlotSize()
    {
        using var icon = LeafTrayIcon.Create(32);
        Assert.Equal(32, icon.Width);
        Assert.Equal(32, icon.Height);
        using var bitmap = icon.ToBitmap();
        Assert.Equal(0, bitmap.GetPixel(0, 0).A);
        Assert.True(CountLeafPixels(bitmap) > 80);
    }

    [Fact]
    public void CurrentTraySlotPixels_IsARealTraySize()
    {
        var slot = LeafTrayIcon.CurrentTraySlotPixels();
        Assert.InRange(slot, 16, LeafTrayIcon.MaxTrayPixels);
    }

    [Fact]
    public void ApplicationIcon_UsesUncompressedShellSizes()
    {
        var rendered = LeafTrayIcon.ApplicationIconBytes();
        AssertIconImages(rendered);

        var path = Path.Combine(RepoRoot(), "packaging", "Assets", "AppIcon.ico");
        var committed = File.ReadAllBytes(path);
        Assert.Equal(rendered, committed);
    }

    private static void AssertIconImages(byte[] icon)
    {
        Assert.Equal(0, BitConverter.ToUInt16(icon, 0));
        Assert.Equal(1, BitConverter.ToUInt16(icon, 2));
        var count = BitConverter.ToUInt16(icon, 4);
        Assert.Equal(LeafTrayIcon.ApplicationIconSizes.Length, count);
        var sizes = new List<int>(count);
        for (var i = 0; i < count; i++)
        {
            var entry = 6 + (i * 16);
            var side = icon[entry] == 0 ? 256 : icon[entry];
            var height = icon[entry + 1] == 0 ? 256 : icon[entry + 1];
            Assert.Equal(side, height);
            Assert.Equal(32, BitConverter.ToUInt16(icon, entry + 6));
            var length = BitConverter.ToInt32(icon, entry + 8);
            var offset = BitConverter.ToInt32(icon, entry + 12);
            Assert.InRange(offset, 6, icon.Length - 40);
            Assert.Equal(40, BitConverter.ToInt32(icon, offset));
            Assert.True(length > 40);
            sizes.Add(side);
        }

        foreach (var expected in new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 })
        {
            Assert.Contains(expected, sizes);
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "VERSION")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("VERSION was not found above the test output.");
    }

    private static int CountLeafPixels(System.Drawing.Bitmap bitmap)
    {
        var count = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A > 200 && pixel.G > pixel.R + 15 && pixel.G > pixel.B + 10)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
