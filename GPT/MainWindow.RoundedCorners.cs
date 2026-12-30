using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace GPT;

public partial class MainWindow
{
    private const int WmNcHitTest = 0x0084;
    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;
    private const int HtBottom = 15;
    private const int HtBottomLeft = 16;
    private const int HtBottomRight = 17;
    private const double ResizeGripSize = 8.0;

    private HwndSource? _windowSource;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ScreenToClient(IntPtr hwnd, ref NativePoint point);

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _windowSource = HwndSource.FromHwnd(hwnd);
        _windowSource?.AddHook(WindowMessageHook);
        UpdateWindowFrameAppearance();

        Closed += (_, _) =>
        {
            _windowSource?.RemoveHook(WindowMessageHook);
            _windowSource = null;
        };
    }

    private IntPtr WindowMessageHook(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message != WmNcHitTest || WindowState == WindowState.Maximized ||
            ResizeMode == ResizeMode.NoResize)
            return IntPtr.Zero;

        long packed = lParam.ToInt64();
        var point = new NativePoint
        {
            X = unchecked((short)(packed & 0xFFFF)),
            Y = unchecked((short)((packed >> 16) & 0xFFFF))
        };

        if (!ScreenToClient(hwnd, ref point))
            return IntPtr.Zero;

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget == null)
            return IntPtr.Zero;

        // WM_NCHITTEST reports physical screen pixels; WPF layout uses DIPs.
        Point dip = source.CompositionTarget.TransformFromDevice.Transform(
            new Point(point.X, point.Y));

        double x = dip.X;
        double y = dip.Y;
        double width = ActualWidth;
        double height = ActualHeight;

        if (x < 0 || y < 0 || x >= width || y >= height)
            return IntPtr.Zero;

        bool left = x < ResizeGripSize;
        bool right = x >= width - ResizeGripSize;
        bool top = y < ResizeGripSize;
        bool bottom = y >= height - ResizeGripSize;

        int hit = top
            ? (left ? HtTopLeft : right ? HtTopRight : HtTop)
            : bottom
                ? (left ? HtBottomLeft : right ? HtBottomRight : HtBottom)
                : left ? HtLeft
                : right ? HtRight
                : 0;

        if (hit == 0)
            return IntPtr.Zero;

        handled = true;
        return new IntPtr(hit);
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateWindowFrameAppearance();

    private void UpdateWindowFrameAppearance()
    {
        if (WindowFrame == null || ActualWidth <= 0 || ActualHeight <= 0)
            return;

        bool maximized = WindowState == WindowState.Maximized;
        double radius = maximized ? 0 : 14;

        WindowFrame.CornerRadius = new CornerRadius(radius);
        WindowFrame.BorderThickness = maximized ? new Thickness(0) : new Thickness(1);

        if (maximized)
        {
            WindowFrame.Clip = null;
        }
        else
        {
            var clip = new RectangleGeometry(
                new Rect(0, 0, WindowFrame.ActualWidth, WindowFrame.ActualHeight),
                radius,
                radius);
            clip.Freeze();
            WindowFrame.Clip = clip;
        }

        MaximizeButton.Content = maximized ? "❐" : "□";
    }
}
