using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace GPT;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += Window_SourceInitialized;
        SizeChanged += Window_SizeChanged;
        StateChanged += (_, _) =>
        {
            UpdateWindowFrameAppearance();
            UpdateWindowControlGlyphs();
        };
        Loaded += MainWindow_Loaded;
        Loaded += (_, _) => UpdateWindowFrameAppearance();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await Browser.EnsureCoreWebView2Async();
            Browser.CoreWebView2.NavigationCompleted += (_, _) =>
            {
                if (Browser.Source != null)
                    AddressInput.Text = Browser.Source.ToString();
            };
            NavigateBrowser("https://chatgpt.com/");
        }
        catch (Exception ex)
        {
            MessageBox.Show("网页浏览器初始化失败。请确认已安装 Microsoft Edge WebView2 Runtime。\\n" + ex.Message,
                "浏览器初始化失败", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        else
        {
            try { DragMove(); }
            catch (InvalidOperationException) { }
        }
        e.Handled = true;
    }

    private void FontIncrease_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2 != null)
            Browser.ZoomFactor = Math.Min(3.0, Browser.ZoomFactor + 0.1);
    }

    private void FontDecrease_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2 != null)
            Browser.ZoomFactor = Math.Max(0.5, Browser.ZoomFactor - 0.1);
    }

    private void FontReset_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CoreWebView2 != null)
            Browser.ZoomFactor = 1.0;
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
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            SendPrompt();
        }
    }

    private void SendPrompt()
    {
        string message = PromptInput.Text.Trim();
        if (message.Length == 0) return;

        if (WelcomePanel.Parent is Panel parent)
            parent.Children.Remove(WelcomePanel);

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
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(isUser ? 22 : 19),
            Padding = new Thickness(19, 15, 19, 15),
            Margin = new Thickness(isUser ? 100 : 0, 10, isUser ? 0 : 100, 10),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
            MaxWidth = 720
        };

        var content = new StackPanel();
        if (!isUser)
        {
            content.Children.Add(new TextBlock
            {
                Text = "✳  GPT",
                Foreground = new SolidColorBrush(ColorFromHex("#10A37F")),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 9)
            });
        }

        content.Children.Add(new TextBlock
        {
            Text = message,
            Foreground = new SolidColorBrush(ColorFromHex("#ECEDEF")),
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 23
        });

        bubble.Child = content;
        ChatMessages.Children.Add(bubble);
    }

    private static Color ColorFromHex(string value) =>
        (Color)ColorConverter.ConvertFromString(value);
}
