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
