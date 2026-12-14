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

    /// <summary>Deep blue for the recording-transport row on a light menu. Not the donate green.</summary>
    internal static readonly Color TransportOnLight = Color.FromArgb(0, 72, 140);

    /// <summary>Light blue for the recording-transport row on a dark menu.</summary>
    internal static readonly Color TransportOnDark = Color.FromArgb(158, 206, 255);

    /// <summary>Deep magenta for Show live chat and Hide live chat on a light menu.</summary>
    internal static readonly Color LiveChatOnLight = Color.FromArgb(112, 0, 88);

    /// <summary>Light magenta for Show live chat and Hide live chat on a dark menu.</summary>
    internal static readonly Color LiveChatOnDark = Color.FromArgb(255, 170, 220);

    internal static Color TextColor(Color menuBackground, bool highContrast, Color highContrastColor) =>
        ChooseTextColor(OnLightBackground, OnDarkBackground, menuBackground, highContrast, highContrastColor);

    internal static Color TransportTextColor(Color menuBackground, bool highContrast, Color highContrastColor) =>
        ChooseTextColor(TransportOnLight, TransportOnDark, menuBackground, highContrast, highContrastColor);

    internal static Color LiveChatTextColor(Color menuBackground, bool highContrast, Color highContrastColor) =>
        ChooseTextColor(LiveChatOnLight, LiveChatOnDark, menuBackground, highContrast, highContrastColor);

    internal static Color ChooseTextColor(
        Color onLight,
        Color onDark,
        Color menuBackground,
        bool highContrast,
        Color highContrastColor)
    {
        if (highContrast)
        {
            return highContrastColor;
        }

        var surface = Opaque(menuBackground);
        var lightContrast = Contrast(onLight, surface);
        var darkContrast = Contrast(onDark, surface);
        if (lightContrast >= darkContrast && lightContrast >= MinimumContrast)
        {
            return onLight;
        }

        if (darkContrast >= MinimumContrast)
        {
            return onDark;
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

    internal static void ApplyToText(ToolStripItemTextRenderEventArgs e, params ToolStripItem[] projectItems)
    {
        var match = false;
        foreach (var item in projectItems)
        {
            if (ReferenceEquals(e.Item, item))
            {
                match = true;
                break;
            }
        }

        if (!match || !e.Item.Enabled)
        {
            return;
        }

        PaintEmphasis(e, TextColor);
    }

    /// <summary>
    /// True when this paint is the recording-transport row. That row is bold elsewhere and uses a
    /// blue that is not the donate green. A disabled row keeps the ordinary menu color.
    /// </summary>
    internal static bool ApplyTransportText(ToolStripItemTextRenderEventArgs e, ToolStripItem? transportItem)
    {
        if (!ReferenceEquals(e.Item, transportItem) || !e.Item.Enabled)
        {
            return false;
        }

        PaintEmphasis(e, TransportTextColor);
        return true;
    }

    /// <summary>
    /// True when this paint is the live chat row. That row is bold and underlined, and uses a
    /// magenta that is not the donate green or the transport blue.
    /// </summary>
    internal static bool ApplyLiveChatText(ToolStripItemTextRenderEventArgs e, ToolStripItem? liveChatItem)
    {
        if (!ReferenceEquals(e.Item, liveChatItem) || !e.Item.Enabled)
        {
            return false;
        }

        PaintEmphasis(e, LiveChatTextColor);
        return true;
    }

    private static void PaintEmphasis(
        ToolStripItemTextRenderEventArgs e,
        Func<Color, bool, Color, Color> colorFor)
    {
        var surface = e.ToolStrip is null ? SystemColors.Menu : MenuSurface(e.ToolStrip);
        e.TextColor = e.Item.Selected || e.Item.Pressed
            ? SystemColors.HighlightText
            : colorFor(surface, SystemInformation.HighContrast, SystemColors.HotTrack);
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
        private readonly ToolStripItem? _transportItem;
        private readonly ToolStripItem? _liveChatItem;
        private readonly ToolStripItem[] _projectItems;

        internal ProfessionalRenderer(
            ToolStripItem? transportItem,
            ToolStripItem? liveChatItem,
            params ToolStripItem[] projectItems)
        {
            _transportItem = transportItem;
            _liveChatItem = liveChatItem;
            _projectItems = projectItems;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!ApplyTransportText(e, _transportItem) && !ApplyLiveChatText(e, _liveChatItem))
            {
                ApplyToText(e, _projectItems);
            }

            base.OnRenderItemText(e);
        }
    }

    internal sealed class SystemRenderer : ToolStripSystemRenderer
    {
        private readonly ToolStripItem? _transportItem;
        private readonly ToolStripItem? _liveChatItem;
        private readonly ToolStripItem[] _projectItems;

        internal SystemRenderer(
            ToolStripItem? transportItem,
            ToolStripItem? liveChatItem,
            params ToolStripItem[] projectItems)
        {
            _transportItem = transportItem;
            _liveChatItem = liveChatItem;
            _projectItems = projectItems;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!ApplyTransportText(e, _transportItem) && !ApplyLiveChatText(e, _liveChatItem))
            {
                ApplyToText(e, _projectItems);
            }

            base.OnRenderItemText(e);
        }
    }
}
