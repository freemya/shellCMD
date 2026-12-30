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
        AddMessage("这是窗口交互原型。当前尚未连接模型服务，因此不会生成真实 AI 回复。", false);
        PromptInput.Clear();
        ConversationScroll.ScrollToEnd();
        PromptInput.Focus();
    }

    private void AddMessage(string message, bool isUser)
    {
        var bubble = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isUser ? "#2B3037" : "#17191D")),
            CornerRadius = new CornerRadius(isUser ? 18 : 0),
            Padding = new Thickness(isUser ? 16 : 4, 13, 16, 13),
            Margin = new Thickness(isUser ? 90 : 0, 8, isUser ? 0 : 90, 8),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
            MaxWidth = 680
        };
        bubble.Child = new TextBlock
        {
            Text = message,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ECEDEF")),
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 23
        };
        ChatMessages.Children.Add(bubble);
    }
}
