using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;

namespace GPT;

public partial class MainWindow : Window
{
    private const string ChatGptUrl = "https://chatgpt.com/";
    private readonly string _browserDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GPT",
        "ChatGPTWebProfile");
    private bool _browserInitialized;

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

        BrowserStatusPanel.Visibility = Visibility.Visible;
        BrowserStatusText.Text = "正在启动内嵌浏览器…";

        try
        {
            Directory.CreateDirectory(_browserDataFolder);
            CoreWebView2Environment environment =
                await CoreWebView2Environment.CreateAsync(
                    browserExecutableFolder: null,
                    userDataFolder: _browserDataFolder);

            await ChatBrowser.EnsureCoreWebView2Async(environment);
            ChatBrowser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            ChatBrowser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            ChatBrowser.CoreWebView2.Settings.AreDevToolsEnabled = true;
            ChatBrowser.CoreWebView2.Settings.IsZoomControlEnabled = true;

            // Keep target=_blank and window.open navigation inside this one view.
            ChatBrowser.CoreWebView2.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (!string.IsNullOrWhiteSpace(args.Uri))
                    ChatBrowser.CoreWebView2.Navigate(args.Uri);
            };

            ChatBrowser.CoreWebView2.ProcessFailed += (_, args) =>
            {
                Dispatcher.Invoke(() =>
                {
                    ChatBrowser.Visibility = Visibility.Collapsed;
                    BrowserStatusPanel.Visibility = Visibility.Visible;
                    BrowserStatusText.Text =
                        $"网页内核进程异常（{args.ProcessFailedKind}）。点击重新加载恢复页面。";
                });
            };

            ChatBrowser.NavigationCompleted += (_, args) =>
            {
                if (args.IsSuccess)
                {
                    BrowserStatusPanel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    ChatBrowser.Visibility = Visibility.Collapsed;
                    BrowserStatusPanel.Visibility = Visibility.Visible;
                    BrowserStatusText.Text =
                        $"页面加载失败：{args.WebErrorStatus}。请检查网络后重新加载。";
                }
            };

            _browserInitialized = true;
            ChatBrowser.Visibility = Visibility.Visible;
            BrowserStatusPanel.Visibility = Visibility.Collapsed;
            ChatBrowser.CoreWebView2.Navigate(ChatGptUrl);
        }
        catch (Exception ex)
        {
            ChatBrowser.Visibility = Visibility.Collapsed;
            BrowserStatusPanel.Visibility = Visibility.Visible;
            BrowserStatusText.Text =
                "无法启动 Microsoft Edge WebView2。请确认已安装 Microsoft Edge WebView2 Runtime，" +
                "并检查网络连接。详细信息：" + ex.Message;
        }
    }

    private async void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (_browserInitialized)
        {
            BrowserStatusPanel.Visibility = Visibility.Collapsed;
            ChatBrowser.Visibility = Visibility.Visible;
            ChatBrowser.Reload();
            return;
        }

        await InitializeBrowserAsync();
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