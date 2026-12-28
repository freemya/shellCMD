
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace CMDEnhancedManager;

public partial class App : Application
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    protected override async void OnStartup(StartupEventArgs e)
    {
        // Use a fresh taskbar identity so Windows does not reuse the previous pinned icon group.
        _ = SetCurrentProcessExplicitAppUserModelID("freemya.CMD.TaskbarIconV2");
        // 管理员辅助进程：保持 CMD 原有启动方式，不创建管理器窗口。
        if (e.Args.Length >= 3 &&
            string.Equals(e.Args[0], "--admin-helper", StringComparison.Ordinal))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            try
            {
                await AdminHelper.RunAsync(e.Args[1], e.Args[2]);
            }
            catch
            {
                // 管理员辅助进程的错误由管道通信处理。
            }

            Shutdown();
            return;
        }

        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;

        try
        {
            // 注册全局 UI 线程异常处理。
            DispatcherUnhandledException += App_DispatcherUnhandledException;

            var mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();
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
                "CMD Enhanced Manager 启动错误\r\n" +
                "时间：" + DateTime.Now + "\r\n\r\n" +
                ex + "\r\n\r\n" +
                "内部异常：\r\n" +
                ex.InnerException;

            File.WriteAllText(logPath, details, Encoding.UTF8);

            MessageBox.Show(
                details + "\r\n\r\n日志位置：" + logPath,
                "程序运行错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            MessageBox.Show(
                ex.ToString(),
                "程序运行错误",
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

        using var pipeReader = new StreamReader(
            pipe,
            new UTF8Encoding(false),
            false,
            4096,
            true);

        using var pipeWriter = new StreamWriter(
            pipe,
            new UTF8Encoding(false),
            4096,
            true)
        {
            AutoFlush = true
        };

        string? receivedNonce = await pipeReader.ReadLineAsync();

        if (!string.Equals(receivedNonce, nonce, StringComparison.Ordinal))
            throw new InvalidOperationException("管理员会话验证失败。");

        string cmdPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "cmd.exe");

        var startInfo = new ProcessStartInfo
        {
            FileName = cmdPath,
            Arguments = "/D /Q /K",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
            WorkingDirectory = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile)
        };

        using var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true
        };

        var writeLock = new object();

        var temporaryFiles =
            new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

        void SendPipeLine(string line)
        {
            try
            {
                lock (writeLock)
                {
                    if (pipe.IsConnected)
                        pipeWriter.WriteLine(line);
                }
            }
            catch
            {
            }
        }

        void SendOutput(string? line)
        {
            if (line == null)
                return;

            if (temporaryFiles.TryRemove(line, out string? tempFile))
            {
                try
                {
                    if (File.Exists(tempFile))
                        File.Delete(tempFile);
                }
                catch
                {
                }
            }

            string encoded = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(line));

            SendPipeLine("OUT|" + encoded);
        }

        process.OutputDataReceived += (_, args) => SendOutput(args.Data);
        process.ErrorDataReceived += (_, args) => SendOutput(args.Data);
        process.Exited += (_, _) => SendPipeLine("EXIT");

        if (!process.Start())
            throw new InvalidOperationException("无法启动管理员 CMD 进程。");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        process.StandardInput.WriteLine("chcp 65001>nul");
        process.StandardInput.Flush();

        SendPipeLine("PID|" + process.Id);

        try
        {
            while (pipe.IsConnected && !process.HasExited)
            {
                string? message = await pipeReader.ReadLineAsync();

                if (message == null || message == "EXIT")
                    break;

                if (!message.StartsWith("RUN|", StringComparison.Ordinal))
                    continue;

                string script;

                try
                {
                    script = Encoding.UTF8.GetString(
                        Convert.FromBase64String(message[4..]));
                }
                catch
                {
                    SendPipeLine("ERROR|管理员命令数据解码失败");
                    continue;
                }

                string tempFile = Path.Combine(
                    Path.GetTempPath(),
                    "CMDEnhancedManager_" +
                    Guid.NewGuid().ToString("N") +
                    ".cmd");

                try
                {
                    File.WriteAllText(
                        tempFile,
                        script,
                        new UTF8Encoding(false));

                    string marker = ExtractMarker(script);

                    if (!string.IsNullOrEmpty(marker))
                        temporaryFiles[marker] = tempFile;

                    process.StandardInput.WriteLine(
                        "call \"" + tempFile + "\"");

                    process.StandardInput.Flush();
                }
                catch
                {
                    try
                    {
                        if (File.Exists(tempFile))
                            File.Delete(tempFile);
                    }
                    catch
                    {
                    }

                    throw;
                }
            }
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

            foreach (string file in temporaryFiles.Values)
            {
                try
                {
                    if (File.Exists(file))
                        File.Delete(file);
                }
                catch
                {
                }
            }
        }
    }

    private static string ExtractMarker(string script)
    {
        string[] lines = script.Replace("\r\n", "\n").Split('\n');

        for (int i = lines.Length - 1; i >= 0; i--)
        {
            string line = lines[i].Trim();

            if (line.StartsWith("@echo ", StringComparison.OrdinalIgnoreCase))
                return line[6..].Trim();

            if (line.StartsWith("echo ", StringComparison.OrdinalIgnoreCase))
                return line[5..].Trim();
        }

        return string.Empty;
    }
}
