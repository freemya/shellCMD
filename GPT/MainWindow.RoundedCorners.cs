using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace GPT;

public partial class MainWindow
{
    private const int WmNcHitTest = 0x0084;
    private const int WmDpiChanged = 0x02E0;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13,
        HtTopRight = 14, HtBottom = 15, HtBottomLeft = 16, HtBottomRight = 17;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmWindowCornerDoNotRound = 1;
    private HwndSource? _windowSource;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _windowSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _windowSource?.AddHook(WindowFrameHook);
        ApplyDwmAppearance();
        UpdateWindowFrameAppearance();
    }

    private void ApplyDwmAppearance()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int preference = DwmWindowCornerDoNotRound;
        int dark = 1;
        try
        {
            _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref preference, sizeof(int));
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateWindowFrameAppearance();

    private void UpdateWindowFrameAppearance()
    {
        if (WindowFrame == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        double radius = WindowState == WindowState.Maximized ? 0 : 14;
        WindowFrame.CornerRadius = new CornerRadius(radius);
        WindowFrame.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }

    private IntPtr WindowFrameHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if ((message != WmNcHitTest && message != WmDpiChanged) || WindowState != WindowState.Normal)
            return IntPtr.Zero;
        if (message == WmDpiChanged)
        {
            Dispatcher.BeginInvoke(new Action(UpdateWindowFrameAppearance));
            return IntPtr.Zero;
        }
        long packed = lParam.ToInt64();
        int sx = unchecked((short)(packed & 0xFFFF));
        int sy = unchecked((short)((packed >> 16) & 0xFFFF));
        Point p;
        try { p = PointFromScreen(new Point(sx, sy)); }
        catch { return IntPtr.Zero; }

        const double grip = 8;
        bool left = p.X >= 0 && p.X < grip, right = p.X <= ActualWidth && p.X > ActualWidth - grip;
        bool top = p.Y >= 0 && p.Y < grip, bottom = p.Y <= ActualHeight && p.Y > ActualHeight - grip;
        int hit = top && left ? HtTopLeft : top && right ? HtTopRight :
            bottom && left ? HtBottomLeft : bottom && right ? HtBottomRight :
            left ? HtLeft : right ? HtRight : top ? HtTop : bottom ? HtBottom : 0;
        if (hit == 0) return IntPtr.Zero;
        handled = true;
        return new IntPtr(hit);
    }

    protected override void OnClosed(EventArgs e)
    {
        _windowSource?.RemoveHook(WindowFrameHook);
        base.OnClosed(e);
    }
}
