using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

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

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleWindowState();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleWindowState()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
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
