using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace GPT;

public partial class MainWindow
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        ApplyDwmAppearance();
        UpdateWindowFrameAppearance();
    }

    private void ApplyDwmAppearance()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int dark = 1;

        try
        {
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateWindowFrameAppearance();

    private void UpdateWindowFrameAppearance()
    {
        if (WindowFrame == null || ActualWidth <= 0 || ActualHeight <= 0) return;

        // Keep the WPF vector clip and WindowChrome radius in sync.
        // Geometry is expressed in device-independent units, so WPF scales it with the monitor DPI.
        double radius = WindowState == WindowState.Maximized ? 0 : 14;
        WindowFrame.CornerRadius = new CornerRadius(radius);

        var clip = new RectangleGeometry(
            new Rect(0, 0, WindowFrame.ActualWidth, WindowFrame.ActualHeight),
            radius,
            radius);
        clip.Freeze();
        WindowFrame.Clip = clip;

        WindowChrome? chrome = WindowChrome.GetWindowChrome(this);
        if (chrome != null)
            chrome.CornerRadius = new CornerRadius(radius);

        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }
}
