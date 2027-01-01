using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace GPT;

public partial class App : Application
{
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GPTDesktop", "startup-error.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            WriteStartupError(args.Exception);
            MessageBox.Show("程序发生错误，详细信息已写入：\n" + LogPath + "\n\n" + args.Exception.Message,
                "GPT 启动错误", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                WriteStartupError(exception);
        };

        base.OnStartup(e);
    }

    private static void WriteStartupError(Exception exception)
    {
        try
        {
            string? directory = Path.GetDirectoryName(LogPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.AppendAllText(LogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exception}\r\n\r\n");
        }
        catch
        {
            // Logging must never prevent the application from starting.
        }
    }
}
