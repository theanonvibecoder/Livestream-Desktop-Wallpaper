using System.Reflection;
using System.Windows.Forms;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Closes the tray balloon Windows showed for this icon. An empty info tip is the shell's
/// hide request. A later note replaces the balloon and is left alone.
/// </summary>
internal static class TrayBalloon
{
    private const int NimModify = 0x00000001;
    private const int NifInfo = 0x00000010;

    private static readonly FieldInfo? WindowField =
        typeof(NotifyIcon).GetField("window", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo? IdField =
        typeof(NotifyIcon).GetField("id", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly Type? DataType =
        typeof(NotifyIcon).Assembly.GetType("System.Windows.Forms.NativeMethods+NOTIFYICONDATA");

    private static readonly MethodInfo? ShellNotify =
        typeof(NotifyIcon).Assembly
            .GetType("System.Windows.Forms.UnsafeNativeMethods")
            ?.GetMethod("Shell_NotifyIcon", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

    internal static bool TryHide(NotifyIcon icon)
    {
        if (WindowField is null || IdField is null || DataType is null || ShellNotify is null)
        {
            return false;
        }

        try
        {
            if (WindowField.GetValue(icon) is not NativeWindow window || window.Handle == IntPtr.Zero)
            {
                return false;
            }

            if (IdField.GetValue(icon) is not int id)
            {
                return false;
            }

            var data = Activator.CreateInstance(DataType);
            if (data is null)
            {
                return false;
            }

            Set(data, "hWnd", window.Handle);
            Set(data, "uID", id);
            Set(data, "uFlags", NifInfo);
            Set(data, "szTip", string.Empty);
            Set(data, "szInfo", string.Empty);
            Set(data, "szInfoTitle", string.Empty);
            var result = ShellNotify.Invoke(null, new[] { NimModify, data });
            return result is int code && code != 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Tray notice did not close: {ex.Message}");
            return false;
        }
    }

    private static void Set(object data, string field, object value)
    {
        data.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?.SetValue(data, value);
    }
}
