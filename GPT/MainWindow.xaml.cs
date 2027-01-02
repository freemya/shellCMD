using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace GPT;

public partial class MainWindow : Window
{
    private const string SettingsFileName = "window-settings.json";
    private const string WebViewDataDirectory = @"D:\GPTLocalAgentData";
    private const string NewChatImeRecoveryMessage = "gpt-new-chat-ime-recovery";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private sealed class WindowSettings
    {
        public double Width { get; set; } = 1440;
        public double Height { get; set; } = 920;
        public double Left { get; set; } = 100;
        public double Top { get; set; } = 100;
        public bool IsMaximized { get; set; }
        public double ZoomFactor { get; set; } = 1.0;
    }

    private WindowSettings _settings = new();
    private bool _settingsLoaded;

    public MainWindow()
    {
        InitializeComponent();
        LoadWindowSettings();
        SourceInitialized += Window_SourceInitialized;
        SizeChanged += Window_SizeChanged;
        StateChanged += (_, _) => UpdateWindowControlGlyphs();
        Loaded += MainWindow_Loaded;
        Closing += (_, _) => SaveWindowSettings();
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
            if (Browser.CoreWebView2 != null) _settings.ZoomFactor = Browser.ZoomFactor;

            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, SettingsFileName),
                JsonSerializer.Serialize(_settings, JsonOptions));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("保存窗口设置失败: " + ex.Message);
        }
    }

    private static double Clamp(double value, double min, double max) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : min;

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(WebViewDataDirectory);
            var environment = await CoreWebView2Environment.CreateAsync(null, WebViewDataDirectory);
            await Browser.EnsureCoreWebView2Async(environment);
            Browser.CoreWebView2.NavigationCompleted += (_, _) =>
            {
                if (Browser.Source != null) AddressInput.Text = Browser.Source.ToString();
            };
            Browser.CoreWebView2.WebMessageReceived += Browser_WebMessageReceived;
            await Browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(NewChatImeRecoveryScript);
            Browser.ZoomFactor = Clamp(_settings.ZoomFactor, 0.5, 3.0);
            NavigateBrowser("https://chatgpt.com/");
        }
        catch (Exception ex)
        {
            MessageBox.Show("网页浏览器初始化失败。请确认已安装 Microsoft Edge WebView2 Runtime，并检查 D:\\GPTLocalAgentData 是否可读写。\\n" + ex.Message,
                "浏览器初始化失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Detect the ChatGPT web app's own New Chat action. The composer is recreated
    // during SPA transitions, so restore its DOM focus after the new conversation
    // surface has settled, then hand focus back to WebView2 asynchronously.
    private const string NewChatImeRecoveryScript = """
        (() => {
          if (window.__gptNewChatImeRecoveryInstalled) return;
          window.__gptNewChatImeRecoveryInstalled = true;

          document.addEventListener('click', event => {
            const button = event.target instanceof Element
              ? event.target.closest('button, [role="button"], a')
              : null;
            if (!button) return;

            const label = [
              button.getAttribute('aria-label') || '',
              button.getAttribute('data-testid') || '',
              button.innerText || ''
            ].join(' ').toLowerCase();

            const isNewChat =
              button.matches('[data-testid="create-new-chat-button"]') ||
              /new chat|新建聊天|新聊天|新对话/.test(label);
            if (!isNewChat) return;

            // Wait for the SPA route or composer node to change before restoring focus.
            const initialUrl = location.href;
            const initialEditor = document.querySelector(
              '#prompt-textarea, textarea[placeholder], [contenteditable="true"][data-placeholder]'
            );
            let attempts = 0;
            const timer = window.setInterval(() => {
              attempts++;
              const editor = document.querySelector(
                '#prompt-textarea, textarea[placeholder], [contenteditable="true"][data-placeholder]'
              );
              const transitionObserved =
                location.href !== initialUrl || (editor && editor !== initialEditor);

              if (editor && (transitionObserved || attempts >= 8)) {
                window.clearInterval(timer);
                editor.focus({ preventScroll: true });
                if (document.activeElement === editor) {
                  window.chrome?.webview?.postMessage('gpt-new-chat-ime-recovery');
                }
              } else if (attempts >= 12) {
                window.clearInterval(timer);
              }
            }, 150);
          }, true);
        })();
        """;

    private async void Browser_WebMessageReceived(
        object? sender,
        CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!string.Equals(e.TryGetWebMessageAsString(), NewChatImeRecoveryMessage,
                StringComparison.Ordinal))
            return;

        try
        {
            // Let the SPA finish its transition, then restore WPF keyboard focus.
            // The WPF WebView2 control does not expose CoreWebView2Controller;
            // its Focus() method is the supported host-side focus entry point.
            await Task.Delay(100);

            await Dispatcher.InvokeAsync(() =>
            {
                if (!IsActive || !Browser.IsVisible || Browser.CoreWebView2 == null)
                    return;

                Browser.Focus();
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("新会话输入焦点恢复失败: " + ex.Message);
        }
    }

    private void BrowserBack_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2?.CanGoBack == true) Browser.CoreWebView2.GoBack();
    }
    private void BrowserForward_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2?.CanGoForward == true) Browser.CoreWebView2.GoForward();
    }
    private void BrowserNavigate_Click(object sender, RoutedEventArgs e) => NavigateFromAddress();
    private void AddressInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; NavigateFromAddress(); }
    }
    private void NavigateFromAddress()
    {
        string address = AddressInput.Text.Trim();
        if (address.Length == 0) return;
        if (!address.Contains("://", StringComparison.Ordinal))
            address = address.Contains(' ') ? "https://www.bing.com/search?q=" + Uri.EscapeDataString(address) : "https://" + address;
        NavigateBrowser(address);
    }
    private void NavigateBrowser(string address)
    {
        if (Browser.CoreWebView2 == null) return;
        if (Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            AddressInput.Text = uri.ToString();
            Browser.CoreWebView2.Navigate(uri.ToString());
        }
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
    private void FontIncrease_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2 != null) Browser.ZoomFactor = Math.Min(3.0, Browser.ZoomFactor + 0.1);
    }
    private void FontDecrease_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2 != null) Browser.ZoomFactor = Math.Max(0.5, Browser.ZoomFactor - 0.1);
    }
    private void FontReset_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2 != null) Browser.ZoomFactor = 1.0;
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
    private void NewChat_Click(object sender, RoutedEventArgs e)
    {
        ChatMessages.Children.Clear();
        ChatMessages.Children.Add(WelcomePanel);
        PromptInput.Clear();
        PromptInput.Focus();
    }
    private void Send_Click(object sender, RoutedEventArgs e) => SendPrompt();
    private void PromptInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; SendPrompt(); }
    }
    private void SendPrompt()
    {
        string message = PromptInput.Text.Trim();
        if (message.Length == 0) return;
        if (WelcomePanel.Parent is Panel parent) parent.Children.Remove(WelcomePanel);
        AddMessage(message, true);
        AddMessage("这是 GPT 桌面界面的交互预览。当前版本尚未连接模型服务，因此不会生成真实 AI 回复。", false);
        PromptInput.Clear();
        ConversationScroll.ScrollToEnd();
        PromptInput.Focus();
    }
    private void AddMessage(string message, bool isUser)
    {
        var bubble = new Border
        {
            Background = new SolidColorBrush(ColorFromHex(isUser ? "#30353D" : "#22272E")),
            BorderBrush = new SolidColorBrush(ColorFromHex(isUser ? "#30353D" : "#343B44")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(isUser ? 22 : 19),
            Padding = new Thickness(19, 15, 19, 15), Margin = new Thickness(isUser ? 100 : 0, 10, isUser ? 0 : 100, 10),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Stretch, MaxWidth = 720
        };
        var content = new StackPanel();
        if (!isUser) content.Children.Add(new TextBlock
        {
            Text = "✳  GPT", Foreground = new SolidColorBrush(ColorFromHex("#10A37F")),
            FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 9)
        });
        content.Children.Add(new TextBlock
        {
            Text = message, Foreground = new SolidColorBrush(ColorFromHex("#ECEDEF")),
            FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 23
        });
        bubble.Child = content;
        ChatMessages.Children.Add(bubble);
    }
    private static Color ColorFromHex(string value) => (Color)ColorConverter.ConvertFromString(value);
}
