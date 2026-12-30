using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;

namespace GPT;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += Window_SourceInitialized;
        SizeChanged += Window_SizeChanged;
        StateChanged += (_, _) => UpdateWindowFrameAppearance();
        Loaded += (_, _) => UpdateWindowFrameAppearance();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        DependencyObject? current = e.OriginalSource as DependencyObject;
        while (current != null && !ReferenceEquals(current, sender))
        {
            if (current is Button) return;
            current = VisualTreeHelper.GetParent(current);
        }

        if (e.ClickCount == 2) ToggleWindowState();
        else
        {
            try { DragMove(); }
            catch (InvalidOperationException) { }
        }
        e.Handled = true;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        ToggleWindowState();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleWindowState()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }
}
