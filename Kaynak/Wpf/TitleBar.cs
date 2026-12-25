using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace YerelDisk.Wpf;

// Windows draws the title bar and knows nothing about the theme of the application, so every window has to tell it: when it gets its
// handle, and again when the theme changes while it is open.
internal static class TitleBar
{
    static bool dark;

    internal static void Attach(Window window) => window.SourceInitialized += (_, _) => Apply(window);
    internal static void Follow(bool useDark)
    {
        dark = useDark;
        foreach (Window window in Application.Current.Windows) Apply(window);
    }
    static void Apply(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle; int value = dark ? 1 : 0;
        // A Windows without this setting answers with an error, and the title bar stays as it was.
        if (handle != 0) _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref value, sizeof(int));
    }

    const int UseImmersiveDarkMode = 20;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
