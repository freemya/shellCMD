using System;
using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace GPT;

public partial class MainWindow : Window
{
    private const string DataDirectory = @"D:\GPTLocalAgentData";
    private const string WebViewDirectory = @"D:\GPTLocalAgentData\WebView2";
    private const double DefaultZoomFactor = 0.85;
    private const double MinZoomFactor = 0.70;
    private const double MaxZoomFactor = 1.50;
    private const double ZoomStep = 0.10;
    private double _zoomFactor = DefaultZoomFactor;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);
    private static readonly string WindowSettingsPath =
        Path.Combine(AppContext.BaseDirectory, "window-settings.json");
    private readonly DispatcherTimer _windowSettingsTimer =
        new() { Interval = TimeSpan.FromMilliseconds(500) };

    private sealed class WindowSettings
    {
        public double Width { get; set; }
        public double Height { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public bool IsMaximized { get; set; }
        public double ZoomFactor { get; set; } = DefaultZoomFactor;
    }

    public MainWindow()
    {
        InitializeComponent();
        RestoreWindowSettings();
        _windowSettingsTimer.Tick += (_, _) =>
        {
            _windowSettingsTimer.Stop();
            SaveWindowSettings();
        };
        SizeChanged += Window_SizeChanged;
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(UpdateNativeWindowRegion, DispatcherPriority.Loaded);
        SizeChanged += (_, _) => ScheduleWindowSettingsSave();
        StateChanged += (_, _) => ScheduleWindowSettingsSave();
        Closing += (_, _) =>
        {
            _windowSettingsTimer.Stop();
            SaveWindowSettings();
        };
        Loaded += MainWindow_Loaded;
    }

    private void RestoreWindowSettings()
    {
        try
        {
            if (!File.Exists(WindowSettingsPath))
                return;

            var settings = JsonSerializer.Deserialize<WindowSettings>(
                File.ReadAllText(WindowSettingsPath));
            if (settings == null ||
                !double.IsFinite(settings.Width) || !double.IsFinite(settings.Height) ||
                !double.IsFinite(settings.Left) || !double.IsFinite(settings.Top) ||
                settings.Width < MinWidth || settings.Height < MinHeight ||
                settings.Width > 10000 || settings.Height > 10000)
                return;

            Width = settings.Width;
            Height = settings.Height;
            Left = settings.Left;
            Top = settings.Top;
            if (double.IsFinite(settings.ZoomFactor) && settings.ZoomFactor >= MinZoomFactor && settings.ZoomFactor <= MaxZoomFactor)
                _zoomFactor = settings.ZoomFactor;
            if (settings.IsMaximized)
                WindowState = WindowState.Maximized;
        }
        catch
        {
            // Ignore invalid or inaccessible settings and use the XAML defaults.
        }
    }

    private void ScheduleWindowSettingsSave()
    {
        _windowSettingsTimer.Stop();
        _windowSettingsTimer.Start();
    }

    private void SaveWindowSettings()
    {
        try
        {
            var bounds = WindowState == WindowState.Normal ? RestoreBounds : RestoreBounds;
            if (bounds.Width < MinWidth || bounds.Height < MinHeight ||
                !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top))
                return;

            var settings = new WindowSettings
            {
                Width = bounds.Width,
                Height = bounds.Height,
                Left = bounds.Left,
                Top = bounds.Top,
                IsMaximized = WindowState == WindowState.Maximized,
                ZoomFactor = _zoomFactor
            };

            var json = JsonSerializer.Serialize(settings,
                new JsonSerializerOptions { WriteIndented = true });
            var tempPath = WindowSettingsPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, WindowSettingsPath, true);
        }
        catch
        {
            // Window preferences must never prevent the application from closing.
        }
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
            GPTBrowser.ZoomFactor = _zoomFactor;
            GPTBrowser.Source = new Uri("https://chatgpt.com/");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "网页版 GPT 启动失败。\n\n请确认 D 盘可用，并已安装 Microsoft Edge WebView2 Runtime。\n\n详细信息：" + ex.Message,
                "GPT 启动错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void ZoomInButton_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomFactor + ZoomStep);

    private void ZoomOutButton_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomFactor - ZoomStep);

    private void ZoomResetButton_Click(object sender, RoutedEventArgs e) => SetZoom(DefaultZoomFactor);

    private void SetZoom(double value)
    {
        _zoomFactor = Math.Clamp(Math.Round(value, 2), MinZoomFactor, MaxZoomFactor);
        if (GPTBrowser?.CoreWebView2 != null)
            GPTBrowser.ZoomFactor = _zoomFactor;
        ScheduleWindowSettingsSave();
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

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(UpdateNativeWindowRegion, DispatcherPriority.Loaded);
    }

    private void UpdateNativeWindowRegion()
    {
        if (!IsLoaded || WindowState == WindowState.Minimized) return;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        if (WindowState == WindowState.Maximized)
        {
            SetWindowRgn(hwnd, IntPtr.Zero, true);
            return;
        }

        if (!GetWindowRect(hwnd, out NativeRect rect)) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        int diameter = Math.Max(1, (int)Math.Round(28 * scale));
        IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter);
        if (region == IntPtr.Zero) return;

        // SetWindowRgn owns the region after a successful call.
        if (SetWindowRgn(hwnd, region, true) == 0)
            DeleteObject(region);
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(IntPtr hObject);

    private void UpdateMaximizeButton()
    {
        if (MaximizeButton == null)
            return;
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "❐" : "□";
        MaximizeButton.ToolTip = maximized ? "还原" : "最大化";
        UpdateWindowFrameAppearance();
        Dispatcher.BeginInvoke(UpdateNativeWindowRegion, DispatcherPriority.Loaded);
    }
}
