using System;
using System.Windows;
using System.Windows.Media;

namespace GPT;

public partial class MainWindow
{
    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        UpdateWindowFrameAppearance();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateWindowFrameAppearance();
    }

    private void UpdateWindowFrameAppearance()
    {
        if (WindowFrame == null || WindowFrame.ActualWidth <= 0 || WindowFrame.ActualHeight <= 0)
            return;

        double radius = WindowState == WindowState.Maximized ? 0 : 14;
        WindowFrame.CornerRadius = new CornerRadius(radius);
        WindowFrame.Clip = new RectangleGeometry(
            new Rect(0, 0, WindowFrame.ActualWidth, WindowFrame.ActualHeight), radius, radius);
    }
}
