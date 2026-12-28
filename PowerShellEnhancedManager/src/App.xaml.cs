
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace PowerShellEnhancedManager;

public partial class App : Application
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    protected override async void OnStartup(StartupEventArgs e)
    {
        // Use a fresh taskbar identity so Windows does not reuse the previous pinned icon group.
        _ = SetCurrentProcessExplicitAppUserModelID("freemya.SHELL.TaskbarIconV2");
        base.OnStartup(e);

        if (e.Args.Length == 3 && e.Args[0] == "--admin-helper")
        {
            try
            {
                await AdminHelper.RunAsync(e.Args[1], e.Args[2]);
            }
            catch
            {
            }

            Shutdown();
            return;
        }

        try
        {
            DispatcherUnhandledException += App_DispatcherUnhandledException;

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            ShowStartupError(ex);
            Shutdown(-1);
        }
    }

    private void App_DispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        ShowStartupError(e.Exception);
        e.Handled = true;
    }

    private static void ShowStartupError(Exception ex)
    {
        try
        {
            string logPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "启动错误日志.txt");

            string details =
                "PowerShell Enhanced Manager 启动错误\r\n" +
                "时间：" + DateTime.Now + "\r\n\r\n" +
                ex + "\r\n\r\n" +
                "内部异常：\r\n" +
                ex.InnerException;

            File.WriteAllText(logPath, details, Encoding.UTF8);

            MessageBox.Show(
                details + "\r\n\r\n日志位置：" + logPath,
                "程序启动失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            MessageBox.Show(
                ex.ToString(),
                "程序启动失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}

internal static class AdminHelper
{
    public static async Task RunAsync(string pipeName, string nonce)
    {
        using var pipe = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);

        await pipe.ConnectAsync(15000);

        using var reader = new StreamReader(
            pipe,
            new UTF8Encoding(false),
            false,
            4096,
            true);

        using var writer = new StreamWriter(
            pipe,
            new UTF8Encoding(false),
            4096,
            true)
        {
            AutoFlush = true
        };

        string? receivedNonce = await reader.ReadLineAsync();

        if (!string.Equals(receivedNonce, nonce, StringComparison.Ordinal))
            return;

        string powershell = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");

        var psi = new ProcessStartInfo
        {
            FileName = powershell,
            Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = new Process
        {
            StartInfo = psi,
            EnableRaisingEvents = true
        };

        object writeLock = new();

        void Send(string message)
        {
            lock (writeLock)
            {
                try
                {
                    writer.WriteLine(message);
                    writer.Flush();
                }
                catch
                {
                }
            }
        }

        void SendOutput(string? line)
        {
            if (line == null)
                return;

            Send("OUT|" + Convert.ToBase64String(
                Encoding.UTF8.GetBytes(line)));
        }

        process.OutputDataReceived += (_, a) => SendOutput(a.Data);
        process.ErrorDataReceived += (_, a) => SendOutput(a.Data);

        if (!process.Start())
            return;

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        process.StandardInput.WriteLine(
            "[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false); " +
            "[Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false); " +
            "$OutputEncoding = [System.Text.UTF8Encoding]::new($false)");

        process.StandardInput.Flush();

        Send("PID|" + process.Id);

        try
        {
            while (!process.HasExited)
            {
                string? command = await reader.ReadLineAsync();

                if (command == null)
                    break;

                await process.StandardInput.WriteLineAsync(command);
                await process.StandardInput.FlushAsync();
            }
        }
        catch
        {
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(true);
            }
            catch
            {
            }

            Send("EXIT");
        }
    }
}
