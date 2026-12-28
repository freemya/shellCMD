using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GPT;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        DependencyObject? current = e.OriginalSource as DependencyObject;
        while (current != null)
        {
            if (current is Button)
                return;
            if (ReferenceEquals(current, TitleBar))
                break;
            current = VisualTreeHelper.GetParent(current);
        }

        if (e.ClickCount == 2)
        {
            ToggleWindowState();
            e.Handled = true;
            return;
        }

        try { DragMove(); }
        catch (InvalidOperationException) { }
        e.Handled = true;
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
        ToggleWindowState();

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        Close();

    private void ToggleWindowState()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        UpdateMaximizeButton();
    }

    private void Window_StateChanged(object? sender, EventArgs e) =>
        UpdateMaximizeButton();

    private void WindowFrame_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateWindowFrameClip();

    private void UpdateWindowFrameClip()
    {
        if (WindowFrame == null || WindowFrame.ActualWidth <= 0 || WindowFrame.ActualHeight <= 0)
            return;

        // WPF CornerRadius paints rounded corners but ClipToBounds remains rectangular.
        // Apply a real rounded geometry so the title bar cannot paint over the top corners.
        double radius = WindowState == WindowState.Maximized ? 0 : 14;
        WindowFrame.Clip = new RectangleGeometry(
            new Rect(0, 0, WindowFrame.ActualWidth, WindowFrame.ActualHeight),
            radius,
            radius);
    }

    private void UpdateMaximizeButton()
    {
        if (MaximizeButton == null)
            return;
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "❐" : "□";
        MaximizeButton.ToolTip = maximized ? "还原" : "最大化";
        UpdateWindowFrameClip();
    }
}
