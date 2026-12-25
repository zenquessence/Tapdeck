using System.Runtime.InteropServices;

namespace Tapdeck.App.Services;

/// <summary>
/// Asks Windows to draw a window's title bar and caption buttons in the dark style (immersive dark mode). Windows 10 builds from
/// 1809 to 1903 use an older attribute number, so that number is tried when the current one is refused. On a build that has
/// neither, the title bar stays light, which is harmless.
/// </summary>
internal static class DarkTitleBar
{
    private const int UseImmersiveDarkMode = 20;
    private const int UseImmersiveDarkModeBefore20H1 = 19;

    /// <summary>Turns dark mode on for <paramref name="hwnd"/>. Call once the window has a handle.</summary>
    public static void Apply(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        int enabled = 1;
        if (DwmSetWindowAttribute(hwnd, UseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(hwnd, UseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);
}
