using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GPT;

public partial class MainWindow : Window
{
    private const string ComposerHint = "向 ChatGPT 发送消息";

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
        MessageList.Children.Clear();
        ConversationScroll.Visibility = Visibility.Collapsed;
        WelcomePanel.Visibility = Visibility.Visible;
        Composer.Clear();
        Composer.Focus();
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

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        string prompt = Composer.Text.Trim();
        if (string.IsNullOrWhiteSpace(prompt) || prompt == ComposerHint) return;

        WelcomePanel.Visibility = Visibility.Collapsed;
        ConversationScroll.Visibility = Visibility.Visible;

        var bubble = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(48, 48, 48)),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(18, 12, 18, 12),
            Margin = new Thickness(0, 0, 0, 18),
            MaxWidth = 560,
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock
            {
                Text = prompt,
                Foreground = Brushes.White,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap
            }
        };
        MessageList.Children.Add(bubble);
        MessageList.Children.Add(new TextBlock
        {
            Text = "界面预览：尚未连接 AI 模型服务。",
            Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 150)),
            FontSize = 12,
            Margin = new Thickness(0, 10, 0, 24)
        });
        Composer.Clear();
        ConversationScroll.ScrollToEnd();
    }
}
