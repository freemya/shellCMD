using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CefSharp;

namespace GPT;

public partial class MainWindow : Window
{
    private const string SettingsFileName = "window-settings.json";
    private const string HomeAddress = "https://chatgpt.com/";
    private const double DefaultZoomLevel = -1.957; // CEF zoom level corresponding to approximately 70%.
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private sealed class WindowSettings
    {
        public double Width { get; set; } = 1120;
        public double Height { get; set; } = 760;
        public double Left { get; set; } = 100;
        public double Top { get; set; } = 100;
        public bool IsMaximized { get; set; }
    }

    private WindowSettings _settings = new();
    private bool _settingsLoaded;

    public MainWindow()
    {
        InitializeComponent();
        LoadWindowSettings();

        Browser.IsBrowserInitializedChanged += Browser_IsBrowserInitializedChanged;
        Browser.AddressChanged += Browser_AddressChanged;
        Browser.LoadingStateChanged += Browser_LoadingStateChanged;

        SourceInitialized += Window_SourceInitialized;
        SizeChanged += Window_SizeChanged;
        StateChanged += (_, _) =>
        {
            UpdateWindowControlGlyphs();
            UpdateWindowFrameAppearance();
        };
        Loaded += (_, _) => UpdateWindowFrameAppearance();
        Closing += (_, _) => SaveWindowSettings();
    }

    private void Browser_IsBrowserInitializedChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
        {
            Browser.ZoomLevel = DefaultZoomLevel;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                BrowserStatus.Text = "已连接互联网 · Chromium 内核";
                AddressInput.Text = Browser.Address ?? HomeAddress;
            }));
        }
    }

    private void Browser_AddressChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() => AddressInput.Text = Browser.Address ?? string.Empty));
    }

    private void Browser_LoadingStateChanged(object? sender, LoadingStateChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            BrowserStatus.Text = e.IsLoading ? "正在加载网页…" : "网页已加载";
        }));
    }

    private void LoadWindowSettings()
    {
        string path = Path.Combine(AppContext.BaseDirectory, SettingsFileName);
        try
        {
            if (File.Exists(path))
                _settings = JsonSerializer.Deserialize<WindowSettings>(File.ReadAllText(path), JsonOptions) ?? new();

            Width = Clamp(_settings.Width, MinWidth, 5000);
            Height = Clamp(_settings.Height, MinHeight, 5000);
            Left = _settings.Left;
            Top = _settings.Top;

            var workArea = SystemParameters.WorkArea;
            if (Left + Width < workArea.Left + 80 || Left > workArea.Right - 80) Left = workArea.Left + 40;
            if (Top + 48 > workArea.Bottom || Top < workArea.Top - Height + 80) Top = workArea.Top + 40;

            if (_settings.IsMaximized) WindowState = WindowState.Maximized;
            _settingsLoaded = true;
        }
        catch
        {
            _settings = new WindowSettings();
            _settingsLoaded = true;
        }
    }

    private void SaveWindowSettings()
    {
        if (!_settingsLoaded) return;
        try
        {
            bool maximized = WindowState == WindowState.Maximized;
            var bounds = RestoreBounds;
            _settings.Width = Math.Max(MinWidth, maximized ? bounds.Width : ActualWidth);
            _settings.Height = Math.Max(MinHeight, maximized ? bounds.Height : ActualHeight);
            _settings.Left = maximized ? bounds.Left : Left;
            _settings.Top = maximized ? bounds.Top : Top;
            _settings.IsMaximized = maximized;

            string path = Path.Combine(AppContext.BaseDirectory, SettingsFileName);
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(_settings, JsonOptions));
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("保存窗口设置失败: " + ex.Message);
        }
    }

    private static double Clamp(double value, double min, double max) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : min;

    private void BrowserBack_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.IsBrowserInitialized && Browser.CanGoBack) Browser.Back();
    }

    private void BrowserForward_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.IsBrowserInitialized && Browser.CanGoForward) Browser.Forward();
    }

    private void BrowserReload_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.IsBrowserInitialized) Browser.Reload();
    }

    private void BrowserNavigate_Click(object sender, RoutedEventArgs e) => NavigateFromAddress();

    private void AddressInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            NavigateFromAddress();
        }
    }

    private void NavigateFromAddress()
    {
        string address = AddressInput.Text.Trim();
        if (address.Length == 0) return;

        if (!address.Contains("://", StringComparison.Ordinal))
        {
            address = address.Contains(' ')
                ? "https://www.google.com/search?q=" + Uri.EscapeDataString(address)
                : "https://" + address;
        }

        if (Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            Browser.Address = uri.ToString();
        }
    }

    private void ChatGptHome_Click(object sender, RoutedEventArgs e) => Browser.Address = HomeAddress;
    private void BrowserHome_Click(object sender, RoutedEventArgs e) => Browser.Address = HomeAddress;

    private void ZoomReset_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.IsBrowserInitialized)
            Browser.ZoomLevel = DefaultZoomLevel;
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
        else { try { DragMove(); } catch (InvalidOperationException) { } }
        e.Handled = true;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleWindowState();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleWindowState()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        UpdateWindowControlGlyphs();
    }

    private void UpdateWindowControlGlyphs()
    {
        if (MaximizeButton != null)
        {
            bool maximized = WindowState == WindowState.Maximized;
            MaximizeButton.Content = maximized ? "❐" : "□";
            MaximizeButton.ToolTip = maximized ? "还原" : "最大化";
        }
    }
}
