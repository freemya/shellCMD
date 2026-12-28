using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace PowerShellEnhancedManager;

public partial class MainWindow
{
    private HwndSource? _windowSource;
    private const int WmNcHitTest = 0x0084;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12;
    private const int HtTopLeft = 13, HtTopRight = 14, HtBottom = 15;
    private const int HtBottomLeft = 16, HtBottomRight = 17;

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _windowSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _windowSource?.AddHook(WindowFrameHook);
        UpdateWindowFrameAppearance();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateWindowFrameAppearance();

    private void UpdateWindowFrameAppearance()
    {
        if (WindowFrame == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        double radius = WindowState == WindowState.Maximized ? 0 : 14;
        WindowFrame.CornerRadius = new CornerRadius(radius);
        WindowFrame.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
    }

    private IntPtr WindowFrameHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmNcHitTest || WindowState != WindowState.Normal) return IntPtr.Zero;
        long packed = lParam.ToInt64();
        int sx = unchecked((short)(packed & 0xFFFF));
        int sy = unchecked((short)((packed >> 16) & 0xFFFF));
        Point p;
        try { p = PointFromScreen(new Point(sx, sy)); }
        catch { return IntPtr.Zero; }

        const double grip = 8.0;
        bool l = p.X >= 0 && p.X < grip, r = p.X <= ActualWidth && p.X > ActualWidth - grip;
        bool t = p.Y >= 0 && p.Y < grip, b = p.Y <= ActualHeight && p.Y > ActualHeight - grip;
        int hit = t && l ? HtTopLeft : t && r ? HtTopRight : b && l ? HtBottomLeft :
                  b && r ? HtBottomRight : l ? HtLeft : r ? HtRight : t ? HtTop : b ? HtBottom : 0;
        if (hit == 0) return IntPtr.Zero;
        handled = true;
        return new IntPtr(hit);
    }

    protected override void OnClosed(EventArgs e)
    {
        _windowSource?.RemoveHook(WindowFrameHook);
        _windowSource = null;
        base.OnClosed(e);
    }
}