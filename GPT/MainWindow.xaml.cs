using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GPT;

public partial class MainWindow : Window
{
    private const string SettingsFileName = "window-settings.json";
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
        SourceInitialized += Window_SourceInitialized;
        SizeChanged += Window_SizeChanged;
        StateChanged += (_, _) => UpdateWindowControlGlyphs();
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
