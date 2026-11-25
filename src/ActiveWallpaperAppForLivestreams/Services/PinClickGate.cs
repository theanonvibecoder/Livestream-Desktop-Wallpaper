namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// A right-click on a tray row pins that stream and must not also play it.
/// The click from that right button is swallowed. A later left press plays,
/// including a press on the row that was just pinned.
/// </summary>
internal sealed class PinClickGate
{
    private bool _rightClickOpen;

    /// <summary>True when this press should toggle the pin.</summary>
    internal bool OnMouseDown(bool rightButton)
    {
        if (rightButton)
        {
            _rightClickOpen = true;
            return true;
        }

        // The right-click's Click, if it was going to fire, already ran before this press.
        _rightClickOpen = false;
        return false;
    }

    /// <summary>False when this click is the rest of the right-click that pinned.</summary>
    internal bool ShouldPlay()
    {
        if (!_rightClickOpen)
        {
            return true;
        }

        _rightClickOpen = false;
        return false;
    }
}
