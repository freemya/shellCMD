using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;

namespace GPT;

public partial class MainWindow : Window
{
    private const string HomeUrl = "https://chatgpt.com/";
    private readonly string _profileFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SimpleBrowser", "WebView2Profile");
    private bool _browserInitialized;
    private bool _isNavigating;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += Window_SourceInitialized;
        SizeChanged += Window_SizeChanged;
        StateChanged += (_, _) =>
        {
            UpdateWindowFrameAppearance();
            UpdateMaximizeButton();
        };
        Loaded += async (_, _) =>
        {
            UpdateWindowFrameAppearance();
            UpdateMaximizeButton();
            await InitializeBrowserAsync();
        };
    }

    private async System.Threading.Tasks.Task InitializeBrowserAsync()
    {
        if (_browserInitialized) return;

        StartupPanel.Visibility = Visibility.Visible;
        StartupStatus.Text = "正在启动 Microsoft Edge WebView2…";

        try
        {
            Directory.CreateDirectory(_profileFolder);
            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null, userDataFolder: _profileFolder);

            await BrowserView.EnsureCoreWebView2Async(environment);
            CoreWebView2 core = BrowserView.CoreWebView2;

            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.IsBuiltInErrorPageEnabled = true;

            core.SourceChanged += (_, _) => UpdateAddressBar();
            core.HistoryChanged += (_, _) => UpdateNavigationButtons();
            core.NavigationStarting += (_, args) =>
            {
                _isNavigating = true;
                StatusText.Text = "正在加载…";
                UpdateNavigationButtons();
                if (!string.IsNullOrWhiteSpace(args.Uri))
                    AddressBox.Text = args.Uri;
            };
            BrowserView.NavigationCompleted += (_, args) =>
            {
                _isNavigating = false;
                UpdateAddressBar();
                UpdateNavigationButtons();
                StatusText.Text = args.IsSuccess
                    ? "加载完成"
                    : $"加载失败：{args.WebErrorStatus}";
            };

            // This is a single-view browser: popups reuse the current page surface.
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? target) &&
                    (target.Scheme == Uri.UriSchemeHttp ||
                     target.Scheme == Uri.UriSchemeHttps))
                {
                    core.Navigate(target.ToString());
                }
            };

            core.DownloadStarting += (_, args) =>
            {
                string fileName = Path.GetFileName(args.ResultFilePath);
                StatusText.Text = string.IsNullOrWhiteSpace(fileName)
                    ? "开始下载…"
                    : $"下载：{fileName}";
            };

            core.ProcessFailed += (_, args) =>
            {
                Dispatcher.Invoke(() =>
                {
                    BrowserView.Visibility = Visibility.Collapsed;
                    StartupPanel.Visibility = Visibility.Visible;
                    StartupStatus.Text =
                        $"网页内核异常：{args.ProcessFailedKind}。请点击重新加载。";
                });
            };

            _browserInitialized = true;
            BrowserView.Visibility = Visibility.Visible;
            StartupPanel.Visibility = Visibility.Collapsed;
            Navigate(HomeUrl);
        }
        catch (Exception ex)
        {
            BrowserView.Visibility = Visibility.Collapsed;
            StartupPanel.Visibility = Visibility.Visible;
            StartupStatus.Text =
                "无法启动 WebView2。请安装 Microsoft Edge WebView2 Runtime 后重试。" +
                Environment.NewLine + ex.Message;
        }
    }

    private void Navigate(string input)
    {
        if (!_browserInitialized || BrowserView.CoreWebView2 == null) return;

        string value = input.Trim();
        if (string.IsNullOrWhiteSpace(value)) return;

        string destination;
        if (Uri.TryCreate(value, UriKind.Absolute, out Uri? parsed) &&
            (parsed.Scheme == Uri.UriSchemeHttp ||
             parsed.Scheme == Uri.UriSchemeHttps))
        {
            destination = parsed.ToString();
        }
        else if (value.Contains(' ') || !value.Contains('.'))
        {
            destination = "https://www.bing.com/search?q=" +
                          Uri.EscapeDataString(value);
        }
        else
        {
            destination = "https://" + value;
        }

        try
        {
            BrowserView.CoreWebView2.Navigate(destination);
            AddressBox.Text = destination;
        }
        catch (UriFormatException)
        {
            StatusText.Text = "网址格式无效";
        }
    }

    private void UpdateAddressBar()
    {
        if (BrowserView?.CoreWebView2 == null) return;
        string? uri = BrowserView.CoreWebView2.Source;
        if (!string.IsNullOrWhiteSpace(uri))
            AddressBox.Text = uri;
    }

    private void UpdateNavigationButtons()
    {
        if (BrowserView?.CoreWebView2 == null) return;
        BackButton.IsEnabled = BrowserView.CoreWebView2.CanGoBack;
        ForwardButton.IsEnabled = BrowserView.CoreWebView2.CanGoForward;
        ReloadButton.Content = _isNavigating ? "×" : "↻";
        ReloadButton.ToolTip = _isNavigating ? "停止加载" : "刷新 (F5)";
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (BrowserView.CoreWebView2?.CanGoBack == true)
            BrowserView.CoreWebView2.GoBack();
    }

    private void Forward_Click(object sender, RoutedEventArgs e)
    {
        if (BrowserView.CoreWebView2?.CanGoForward == true)
            BrowserView.CoreWebView2.GoForward();
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (BrowserView.CoreWebView2 == null) return;
        if (_isNavigating) BrowserView.CoreWebView2.Stop();
        else BrowserView.CoreWebView2.Reload();
    }

    private void Home_Click(object sender, RoutedEventArgs e) => Navigate(HomeUrl);
    private void Go_Click(object sender, RoutedEventArgs e) => Navigate(AddressBox.Text);

    private void AddressBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Navigate(AddressBox.Text);
        e.Handled = true;
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (_browserInitialized)
        {
            BrowserView.Visibility = Visibility.Visible;
            StartupPanel.Visibility = Visibility.Collapsed;
            BrowserView.CoreWebView2?.Reload();
        }
        else
        {
            await InitializeBrowserAsync();
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (control && key == Key.L)
        {
            AddressBox.Focus();
            AddressBox.SelectAll();
            e.Handled = true;
        }
        else if ((control && key == Key.R) || key == Key.F5)
        {
            Reload_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (alt && key == Key.Left)
        {
            Back_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (alt && key == Key.Right)
        {
            Forward_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (key == Key.Escape && AddressBox.IsKeyboardFocusWithin)
        {
            UpdateAddressBar();
            BrowserView.Focus();
            e.Handled = true;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        try { DragMove(); }
        catch (InvalidOperationException) { }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        UpdateMaximizeButton();
    }

    private void UpdateMaximizeButton()
    {
        if (MaximizeButton == null) return;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "还原" : "最大化";
    }
}