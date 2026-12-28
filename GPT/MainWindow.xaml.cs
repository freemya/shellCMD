using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace GPT;

public partial class MainWindow : Window
{
    private const string DataDirectory = @"D:\GPTLocalAgentData";
    private const string WebViewDirectory = @"D:\GPTLocalAgentData\WebView2";

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!Directory.Exists(Path.GetPathRoot(DataDirectory)))
                throw new DirectoryNotFoundException("未检测到 D 盘。请确认 D:\\GPTLocalAgentData 存储目录所在磁盘可用。");

            // CreateDirectory leaves existing files and browser profile data untouched.
            Directory.CreateDirectory(DataDirectory);
            Directory.CreateDirectory(WebViewDirectory);

            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: WebViewDirectory);
            await GPTBrowser.EnsureCoreWebView2Async(environment);

            GPTBrowser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            GPTBrowser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            GPTBrowser.CoreWebView2.Settings.IsZoomControlEnabled = true;
            GPTBrowser.ZoomFactor = 0.85;
            GPTBrowser.Source = new Uri("https://chatgpt.com/");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "网页版 GPT 启动失败。\\n\\n请确认 D 盘可用，并已安装 Microsoft Edge WebView2 Runtime。\\n\\n详细信息：" + ex.Message,
                "GPT 启动错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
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
