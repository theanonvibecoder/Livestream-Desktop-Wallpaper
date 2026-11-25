using System.Drawing;
using System.Windows.Forms;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Bold donate row with a color that stays readable on a light menu, a dark menu,
/// and in High Contrast. The color is chosen when the item is painted. Nothing animates.
/// </summary>
internal static class DonateMenuEmphasis
{
    internal const double MinimumContrast = 4.5;

    /// <summary>Deep green used on a light menu. Distinct from ordinary black menu text.</summary>
    internal static readonly Color OnLightBackground = Color.FromArgb(0, 99, 47);

    /// <summary>Light green used on a dark menu.</summary>
    internal static readonly Color OnDarkBackground = Color.FromArgb(126, 231, 160);

    internal static Color TextColor(Color menuBackground, bool highContrast, Color highContrastColor)
    {
        if (highContrast)
        {
            return highContrastColor;
        }

        var surface = Opaque(menuBackground);
        var onLight = Contrast(OnLightBackground, surface);
        var onDark = Contrast(OnDarkBackground, surface);
        if (onLight >= onDark && onLight >= MinimumContrast)
        {
            return OnLightBackground;
        }

        if (onDark >= MinimumContrast)
        {
            return OnDarkBackground;
        }

        return Contrast(Color.Black, surface) >= Contrast(Color.White, surface)
            ? Color.Black
            : Color.White;
    }

    internal static Color Opaque(Color color) =>
        color.IsEmpty || color.A < 255 ? SystemColors.Menu : color;

    internal static Color MenuSurface(ToolStrip menu)
    {
        if (menu.Renderer is ToolStripProfessionalRenderer professional)
        {
            return Opaque(professional.ColorTable.ToolStripDropDownBackground);
        }

        var back = menu.BackColor;
        return Opaque(back.IsEmpty || back.A < 255 ? SystemColors.Menu : back);
    }

    internal static void ApplyToText(ToolStripItemTextRenderEventArgs e, ToolStripItem donateItem)
    {
        if (!ReferenceEquals(e.Item, donateItem) || !donateItem.Enabled)
        {
            return;
        }

        var surface = e.ToolStrip is null ? SystemColors.Menu : MenuSurface(e.ToolStrip);
        e.TextColor = donateItem.Selected || donateItem.Pressed
            ? SystemColors.HighlightText
            : TextColor(surface, SystemInformation.HighContrast, SystemColors.HotTrack);
    }

    internal static double Contrast(Color text, Color background)
    {
        var lighter = Math.Max(Luminance(text), Luminance(background));
        var darker = Math.Min(Luminance(text), Luminance(background));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(Color color)
    {
        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    private static double Channel(byte component)
    {
        var value = component / 255d;
        return value <= 0.04045
            ? value / 12.92
            : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    internal sealed class ProfessionalRenderer : ToolStripProfessionalRenderer
    {
        private readonly ToolStripItem _donateItem;

        internal ProfessionalRenderer(ToolStripItem donateItem)
        {
            _donateItem = donateItem;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            ApplyToText(e, _donateItem);
            base.OnRenderItemText(e);
        }
    }

    internal sealed class SystemRenderer : ToolStripSystemRenderer
    {
        private readonly ToolStripItem _donateItem;

        internal SystemRenderer(ToolStripItem donateItem)
        {
            _donateItem = donateItem;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            ApplyToText(e, _donateItem);
            base.OnRenderItemText(e);
        }
    }
}
