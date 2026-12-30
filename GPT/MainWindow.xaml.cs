using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GPT;

public partial class MainWindow : Window
{
    private const string ComposerHint = "向 ChatGPT 发送消息";
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(90)
    };

    private readonly GroqChatClient _chatClient = new(SharedHttpClient);
    private readonly List<ChatMessage> _conversation = new();
    private bool _isSending;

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
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        try { DragMove(); }
        catch (InvalidOperationException) { }
    }

    private void NewChat_Click(object sender, RoutedEventArgs e)
    {
        _conversation.Clear();
        MessageList.Children.Clear();
        ApiSetupPanel.Visibility = Visibility.Collapsed;
        ConversationScroll.Visibility = Visibility.Collapsed;
        WelcomePanel.Visibility = Visibility.Visible;
        Composer.Clear();
        Composer.Focus();
    }

    private void ApiSettings_Click(object sender, RoutedEventArgs e)
    {
        WelcomePanel.Visibility = Visibility.Collapsed;
        ConversationScroll.Visibility = Visibility.Collapsed;
        ApiSetupPanel.Visibility = Visibility.Visible;
        ApiSetupStatus.Text = ApiKeyVault.HasKey
            ? "已保存 API Key。密钥由 Windows DPAPI 加密，仅当前 Windows 用户可解密。"
            : "尚未配置 API Key。创建免费 Groq Key 后粘贴到上方。";
        ApiKeyBox.Clear();
        ApiKeyBox.Focus();
    }

    private void BackToChat_Click(object sender, RoutedEventArgs e)
    {
        ApiSetupPanel.Visibility = Visibility.Collapsed;
        if (_conversation.Count == 0)
        {
            WelcomePanel.Visibility = Visibility.Visible;
            ConversationScroll.Visibility = Visibility.Collapsed;
        }
        else
        {
            WelcomePanel.Visibility = Visibility.Collapsed;
            ConversationScroll.Visibility = Visibility.Visible;
            ConversationScroll.ScrollToEnd();
        }
    }

    private void SaveApiKey_Click(object sender, RoutedEventArgs e)
    {
        string key = ApiKeyBox.Password.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            ApiSetupStatus.Text = "请先粘贴 Groq API Key。";
            return;
        }

        try
        {
            ApiKeyVault.Save(key);
            ApiKeyBox.Clear();
            ApiSetupStatus.Text = "保存成功。密钥已使用 Windows DPAPI 加密；现在可以返回聊天并发送消息。";
        }
        catch (Exception ex)
        {
            ApiSetupStatus.Text = $"保存失败：{ex.Message}";
        }
    }

    private void Composer_GotFocus(object sender, RoutedEventArgs e)
    {
        if (Composer.Text == ComposerHint) Composer.Clear();
    }

    private void Composer_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Composer.Text)) Composer.Text = ComposerHint;
    }

    private void Composer_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Send_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (_isSending) return;

        string prompt = Composer.Text.Trim();
        if (string.IsNullOrWhiteSpace(prompt) || prompt == ComposerHint) return;

        string? apiKey;
        try
        {
            apiKey = ApiKeyVault.Load();
        }
        catch (Exception ex)
        {
            ShowApiSetup($"读取本地密钥失败：{ex.Message}");
            return;
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            ShowApiSetup("请先创建并保存免费的 Groq API Key，才能开始联网对话。");
            return;
        }

        WelcomePanel.Visibility = Visibility.Collapsed;
        ApiSetupPanel.Visibility = Visibility.Collapsed;
        ConversationScroll.Visibility = Visibility.Visible;

        _conversation.Add(new ChatMessage("user", prompt));
        AddMessageBubble(prompt, isUser: true);
        Border responseBubble = AddMessageBubble("正在连接免费模型…", isUser: false);

        Composer.Clear();
        _isSending = true;
        SendButton.IsEnabled = false;
        Composer.IsEnabled = false;

        try
        {
            string answer = await _chatClient.SendAsync(apiKey, _conversation);
            _conversation.Add(new ChatMessage("assistant", answer));
            SetBubbleText(responseBubble, answer, isError: false);
        }
        catch (Exception ex)
        {
            SetBubbleText(responseBubble, ex.Message, isError: true);
        }
        finally
        {
            _isSending = false;
            SendButton.IsEnabled = true;
            Composer.IsEnabled = true;
            Composer.Focus();
            ConversationScroll.ScrollToEnd();
        }
    }

    private void ShowApiSetup(string message)
    {
        WelcomePanel.Visibility = Visibility.Collapsed;
        ConversationScroll.Visibility = Visibility.Collapsed;
        ApiSetupPanel.Visibility = Visibility.Visible;
        ApiSetupStatus.Text = message;
    }

    private Border AddMessageBubble(string text, bool isUser)
    {
        var textBlock = new TextBlock
        {
            Text = text,
            Foreground = isUser ? Brushes.White : new SolidColorBrush(Color.FromRgb(232, 232, 232)),
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 22
        };

        var bubble = new Border
        {
            Background = new SolidColorBrush(isUser
                ? Color.FromRgb(52, 52, 52)
                : Color.FromRgb(42, 42, 42)),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(18, 12, 18, 12),
            Margin = new Thickness(0, 0, 0, 14),
            MaxWidth = 700,
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = textBlock
        };

        MessageList.Children.Add(bubble);
        ConversationScroll.ScrollToEnd();
        return bubble;
    }

    private static void SetBubbleText(Border bubble, string text, bool isError)
    {
        if (bubble.Child is not TextBlock textBlock) return;
        textBlock.Text = text;
        textBlock.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(242, 165, 115))
            : new SolidColorBrush(Color.FromRgb(232, 232, 232));
    }
}
