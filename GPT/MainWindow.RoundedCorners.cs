using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GPT;

public partial class MainWindow
{
    private const int WmNcHitTest = 0x0084;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12;
    private const int HtTopLeft = 13, HtTopRight = 14, HtBottom = 15;
    private const int HtBottomLeft = 16, HtBottomRight = 17;
    private HwndSource? _windowSource;
    private bool _regionUpdatePending;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(IntPtr obj);

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _windowSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _windowSource?.AddHook(WindowFrameHook);
        UpdateWindowFrameAppearance();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateWindowFrameAppearance();
        if (!_regionUpdatePending)
        {
            _regionUpdatePending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                _regionUpdatePending = false;
                UpdateWindowFrameAppearance();
            }));
        }
    }

    private void UpdateWindowFrameAppearance()
    {
        if (WindowFrame == null)
            return;

        bool maximized = WindowState == WindowState.Maximized;
        double radius = maximized ? 0 : 14;
        WindowFrame.CornerRadius = new CornerRadius(radius);
        ApplyNativeWindowCorners(radius);
    }

    private void ApplyNativeWindowCorners(double radius)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        if (radius <= 0)
        {
            SetWindowRgn(hwnd, IntPtr.Zero, true);
            return;
        }

        if (!GetWindowRect(hwnd, out NativeRect rect))
            return;

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
            return;

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int diameter = Math.Max(1, (int)Math.Round(radius * 2 * scale));
        IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter);
        if (region == IntPtr.Zero)
            return;

        // SetWindowRgn takes ownership of the region on success.
        if (SetWindowRgn(hwnd, region, true) == 0)
            DeleteObject(region);
    }

    private IntPtr WindowFrameHook(IntPtr hwnd, int message, IntPtr wParam,
        IntPtr lParam, ref bool handled)
    {
        if (message != WmNcHitTest || WindowState != WindowState.Normal)
            return IntPtr.Zero;

        long packed = lParam.ToInt64();
        int sx = unchecked((short)(packed & 0xFFFF));
        int sy = unchecked((short)((packed >> 16) & 0xFFFF));
        Point p;
        try { p = PointFromScreen(new Point(sx, sy)); }
        catch { return IntPtr.Zero; }

        const double grip = 8.0;
        bool l = p.X >= 0 && p.X < grip;
        bool r = p.X <= ActualWidth && p.X > ActualWidth - grip;
        bool t = p.Y >= 0 && p.Y < grip;
        bool b = p.Y <= ActualHeight && p.Y > ActualHeight - grip;

        int hit = t && l ? HtTopLeft : t && r ? HtTopRight :
                  b && l ? HtBottomLeft : b && r ? HtBottomRight :
                  l ? HtLeft : r ? HtRight : t ? HtTop : b ? HtBottom : 0;

        if (hit == 0)
            return IntPtr.Zero;

        handled = true;
        return new IntPtr(hit);
    }
}
