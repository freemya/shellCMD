using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PowerShellEnhancedManager;

public partial class MainWindow
{
    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyWindowRegion();
    }

    private void ApplyWindowRegion()
    {
        if (!IsLoaded)
            return;

        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
            return;

        if (WindowState == WindowState.Maximized ||
            ActualWidth <= 0 || ActualHeight <= 0)
        {
            SetWindowRgn(handle, IntPtr.Zero, true);
            return;
        }

        double scaleX = 1.0;
        double scaleY = 1.0;
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
        {
            scaleX = source.CompositionTarget.TransformToDevice.M11;
            scaleY = source.CompositionTarget.TransformToDevice.M22;
        }

        int width = Math.Max(1, (int)Math.Ceiling(ActualWidth * scaleX));
        int height = Math.Max(1, (int)Math.Ceiling(ActualHeight * scaleY));
        int radius = Math.Max(1, (int)Math.Round(16 * Math.Min(scaleX, scaleY)));

        IntPtr region = CreateRoundRectRgn(
            0, 0, width + 1, height + 1, radius * 2, radius * 2);

        if (region != IntPtr.Zero && SetWindowRgn(handle, region, true) == 0)
            DeleteObject(region);
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateRoundRectRgn(
        int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);
}
