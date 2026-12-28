using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CMDEnhancedManager;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<TaskSession> _sessions = new();
    private readonly Dictionary<TaskSession, SessionRuntime> _runtimes = new();
    private readonly Dictionary<TaskSession, AdminSessionRuntime> _adminRuntimes = new();

    private DispatcherTimer? _timer;

    // 异步历史记录保存控制。
    private readonly object _historySaveSync = new();
    private Task _historySaveTask = Task.CompletedTask;

    private readonly string _dataDir = ResolveDataDirectory();

    private string HistoryPath => Path.Combine(_dataDir, "history.json");
    private string SettingsPath => Path.Combine(_dataDir, "settings.json");

    private TaskSession? _selectedTask;

    private bool _loading;
    private bool _descending = true;
    private bool _selectionSync;
    private bool _sessionsViewUpdate;

    // 确保 Debug / Release 共用项目目录下的 data\cmd。
    private static string ResolveDataDirectory()
    {
        string appBase = AppContext.BaseDirectory;

        var outputDirectory = new DirectoryInfo(
            Path.TrimEndingDirectorySeparator(appBase)
        );

        var binDirectoryInfo = outputDirectory.Parent?.Parent;

        if (
            string.Equals(
                outputDirectory.Name,
                "net10.0-windows",
                StringComparison.OrdinalIgnoreCase
            ) &&
            string.Equals(
                binDirectoryInfo?.Name,
                "bin",
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            var projectRoot = binDirectoryInfo?.Parent;

            if (projectRoot != null)
            {
                string targetDirectory = Path.Combine(
                    projectRoot.FullName,
                    "data",
                    "cmd"
                );

                Directory.CreateDirectory(targetDirectory);

                string binDirectory = Path.Combine(
                    projectRoot.FullName,
                    "bin"
                );

                if (Directory.Exists(binDirectory))
                {
                    var oldDirectories = Directory.GetDirectories(binDirectory)
                        .Select(configuration =>
                            Path.Combine(
                                configuration,
                                "net10.0-windows",
                                "data",
                                "cmd"
                            )
                        )
                        .Where(Directory.Exists)
                        .OrderByDescending(
                            directory => Directory.GetLastWriteTimeUtc(directory)
                        )
                        .ToList();

                    foreach (string fileName in new[]
                    {
                        "history.json",
                        "settings.json"
                    })
                    {
                        string targetFile = Path.Combine(
                            targetDirectory,
                            fileName
                        );

                        if (File.Exists(targetFile))
                            continue;

                        string? oldFile = oldDirectories
                            .Select(directory =>
                                Path.Combine(directory, fileName)
                            )
                            .FirstOrDefault(File.Exists);

                        if (oldFile != null)
                            File.Copy(oldFile, targetFile, false);
                    }
                }

                return targetDirectory;
            }
        }

        return Path.Combine(appBase, "data", "cmd");
    }

    public MainWindow()
    {
        InitializeComponent();
        ApplyExecutableIcon();
        SizeChanged += Window_SizeChanged;
        SourceInitialized += Window_SourceInitialized;

        TaskList.AddHandler(
            ContextMenuService.ContextMenuOpeningEvent,
            new ContextMenuEventHandler(TaskList_ContextMenuOpening),
            true
        );

        Directory.CreateDirectory(_dataDir);

        TaskList.ItemsSource = _sessions;

        LoadSettings();
        LoadHistory();

        RefreshView();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };

        _timer.Tick += (_, _) => UpdateElapsed();
        _timer.Start();

        CreateTask();
    }

    // Read the icon embedded in this executable and assign it to the WPF window.
    private void ApplyExecutableIcon()
    {
        try
        {
            string? executablePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executablePath))
                return;

            using var executableIcon = System.Drawing.Icon.ExtractAssociatedIcon(executablePath);
            if (executableIcon == null)
                return;

            var iconSource = Imaging.CreateBitmapSourceFromHIcon(
                executableIcon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            iconSource.Freeze();
            Icon = iconSource;
        }
        catch
        {
            // Keep the pack-URI icon declared in MainWindow.xaml.
        }
    }

    private void NewTask_Click(object sender, RoutedEventArgs e)
    {
        CreateTask();
    }

    private async void AdminTask_Click(object sender, RoutedEventArgs e)
    {
        NamedPipeServerStream? pipe = null;
        Process? helper = null;

        try
        {
            string pipeName = "CMDManager_" + Guid.NewGuid().ToString("N");
            string nonce = Guid.NewGuid().ToString("N");

            pipe = new NamedPipeServerStream(
                pipeName,
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous
            );

            string exe = Environment.ProcessPath ??
                Process.GetCurrentProcess().MainModule!.FileName!;

            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"--admin-helper {pipeName} {nonce}",
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile
                ),
                WindowStyle = ProcessWindowStyle.Hidden
            };

            helper = Process.Start(psi)
                ?? throw new InvalidOperationException(
                    "无法启动管理员助手进程。"
                );

            await pipe.WaitForConnectionAsync();

            var runtime = new AdminSessionRuntime(helper, pipe);

            var session = new TaskSession
            {
                Name = "管理员 CMD 任务",
                IsAdmin = true,
                IsHistory = false,
                Status = "管理员运行中",
                StartedAt = DateTime.Now
            };

            AddSession(session);

            _adminRuntimes[session] = runtime;

            RefreshView();

            TaskList.SelectedItem = session;

            runtime.Writer.WriteLine(nonce);
            runtime.Writer.Flush();

            _ = ReadAdminMessagesAsync(session, runtime);

            SaveHistory();
        }
        catch (System.ComponentModel.Win32Exception ex)
            when (ex.NativeErrorCode == 1223)
        {
            pipe?.Dispose();

            MessageBox.Show(
                "已取消管理员授权。",
                "管理员模式",
                MessageBoxButton.OK,
                MessageBoxImage.Information
            );
        }
        catch (Exception ex)
        {
            try
            {
                helper?.Kill(true);
            }
            catch
            {
            }

            pipe?.Dispose();

            MessageBox.Show(
                "启动后台管理员会话失败：\n" + ex.Message,
                "管理员模式",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
    }

    private async Task ReadAdminMessagesAsync(
        TaskSession session,
        AdminSessionRuntime runtime)
    {
        try
        {
            while (runtime.Pipe.IsConnected)
            {
                string? line = await runtime.Reader.ReadLineAsync();

                if (line == null)
                    break;

                if (
                    line.StartsWith("PID|", StringComparison.Ordinal) &&
                    int.TryParse(line[4..], out int pid)
                )
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        session.ProcessId = pid;
                        session.Status = "管理员运行中";
                        SaveHistory();
                    });
                }
                else if (
                    line.StartsWith("OUT|", StringComparison.Ordinal)
                )
                {
                    string output = Encoding.UTF8.GetString(
                        Convert.FromBase64String(line[4..])
                    );

                    ReceiveOutput(runtime, output);
                }
                else if (line == "EXIT")
                {
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            if (runtime.Pending != null)
            {
                CompletePending(
                    runtime,
                    "管理员会话连接中断：" + ex.Message
                );
            }
        }
        finally
        {
            await Dispatcher.InvokeAsync(() =>
            {
                session.Status = "已结束";
                session.EndedAt = DateTime.Now;
                session.ProcessId = 0;

                _adminRuntimes.Remove(session);

                SaveHistory();
                RefreshView();
            });

            runtime.Dispose();
        }
    }

    private void CreateTask()
    {
        var session = new TaskSession
        {
            Name = $"CMD 任务 {_sessions.Count + 1}",
            Status = "正在启动"
        };

        AddSession(session);

        RefreshView();

        TaskList.SelectedItem = session;

        StartCMD(session);
    }

    private void AddSession(TaskSession session)
    {
        session.PropertyChanged += SessionChanged;
        _sessions.Add(session);
    }

    private void StartCMD(TaskSession session)
    {
        try
        {
            string cmdPath = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.System
                ),
                "cmd.exe"
            );

            var psi = new ProcessStartInfo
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
                    Environment.SpecialFolder.UserProfile
                )
            };

            var process = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true
            };

            var runtime = new SessionRuntime(process);

            process.OutputDataReceived += (_, args) =>
            {
                if (args.Data != null)
                    ReceiveOutput(runtime, args.Data);
            };

            process.ErrorDataReceived += (_, args) =>
            {
                if (args.Data != null)
                    ReceiveOutput(runtime, args.Data);
            };

            process.Exited += (_, _) =>
                Dispatcher.BeginInvoke(() =>
                {
                    session.Status = "已结束";
                    session.EndedAt ??= DateTime.Now;
                    session.ProcessId = 0;

                    if (runtime.Pending != null)
                    {
                        CompletePending(
                            runtime,
                            "CMD 进程已退出。"
                        );
                    }

                    RefreshSelectedTask();
                    SaveHistory();
                });

            process.Start();

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            // CMD 会话使用 UTF-8。
            process.StandardInput.WriteLine("chcp 65001>nul");
            process.StandardInput.Flush();

            session.ProcessId = process.Id;
            session.StartedAt = DateTime.Now;
            session.EndedAt = null;
            session.Status = "运行中";
            session.IsHistory = false;

            _runtimes[session] = runtime;

            RefreshSelectedTask();
            SaveHistory();
        }
        catch (Exception ex)
        {
            session.Status = "异常";
            session.EndedAt = DateTime.Now;

            MessageBox.Show(
                $"无法启动 CMD：\n{ex.Message}",
                "启动错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
    }

    private void ReceiveOutput(SessionRuntime runtime, string line)
    {
        var pending = runtime.Pending;

        if (pending == null)
            return;

        if (line == pending.Marker)
        {
            CompletePending(runtime, null);
            return;
        }

        lock (pending.OutputLock)
        {
            if (pending.Completed == 0)
                pending.Output.AppendLine(line);
        }
    }

    private void ReceiveOutput(
        AdminSessionRuntime runtime,
        string line)
    {
        var pending = runtime.Pending;

        if (pending == null)
            return;

        if (line == pending.Marker)
        {
            CompletePending(runtime, null);
            return;
        }

        lock (pending.OutputLock)
        {
            if (pending.Completed == 0)
                pending.Output.AppendLine(line);
        }
    }

    private void CompletePending(
        AdminSessionRuntime runtime,
        string? error)
    {
        var pending = runtime.Pending;

        if (
            pending == null ||
            Interlocked.Exchange(ref pending.Completed, 1) != 0
        )
            return;

        pending.Stopwatch.Stop();

        string output;

        lock (pending.OutputLock)
        {
            output = pending.Output.ToString();
        }

        if (!string.IsNullOrEmpty(error))
        {
            output += Environment.NewLine + "[错误] " + error;
        }

        Dispatcher.BeginInvoke(() =>
        {
            int blanks =
                BlankLinesBox.SelectedItem is ComboBoxItem item &&
                int.TryParse(item.Content?.ToString(), out var n)
                    ? n
                    : 0;

            output = output.TrimEnd('\r', '\n') +
                string.Concat(
                    Enumerable.Repeat(Environment.NewLine, blanks)
                );

            pending.Record.Output = output;

            pending.Record.Duration =
                pending.Stopwatch.Elapsed.ToString(
                    @"hh\:mm\:ss\.fff"
                );

            pending.Record.Status =
                error == null ? "执行完成" : "执行异常";

            pending.Completion.TrySetResult(true);

            SaveHistory();
            RefreshView();
        });
    }

    private void CompletePending(
        SessionRuntime runtime,
        string? error)
    {
        var pending = runtime.Pending;

        if (
            pending == null ||
            Interlocked.Exchange(ref pending.Completed, 1) != 0
        )
            return;

        pending.Stopwatch.Stop();

        string output;

        lock (pending.OutputLock)
        {
            output = pending.Output.ToString();
        }

        if (!string.IsNullOrEmpty(error))
        {
            output += Environment.NewLine + "[错误] " + error;
        }

        Dispatcher.BeginInvoke(() =>
        {
            int blanks =
                BlankLinesBox.SelectedItem is ComboBoxItem item &&
                int.TryParse(item.Content?.ToString(), out var n)
                    ? n
                    : 0;

            output = output.TrimEnd('\r', '\n') +
                string.Concat(
                    Enumerable.Repeat(Environment.NewLine, blanks)
                );

            pending.Record.Output = output;

            pending.Record.Duration =
                pending.Stopwatch.Elapsed.ToString(
                    @"hh\:mm\:ss\.fff"
                );

            pending.Record.Status =
                error == null ? "执行完成" : "执行异常";

            pending.Completion.TrySetResult(true);

            SaveHistory();
            RefreshView();
        });
    }

    private async void RunCommand_Click(
        object sender,
        RoutedEventArgs e)
    {
        await RunCommandAsync();
    }

    private async Task RunCommandAsync()
    {
        var session = _selectedTask;

        if (session == null)
        {
            MessageBox.Show("请先选择一个任务。");
            return;
        }

        string command = CommandInput.Text;

        if (string.IsNullOrWhiteSpace(command))
            return;

        bool isAdmin = _adminRuntimes.TryGetValue(
            session,
            out var adminRuntime
        );

        _runtimes.TryGetValue(session, out var runtime);

        if (
            (!isAdmin &&
                (runtime == null || runtime.Process.HasExited)) ||
            (isAdmin &&
                (adminRuntime == null || adminRuntime.Helper.HasExited))
        )
        {
            MessageBox.Show(
                "当前任务没有运行中的 CMD 进程。请新建任务。"
            );

            return;
        }

        var gate = isAdmin
            ? adminRuntime!.Gate
            : runtime!.Gate;

        await gate.WaitAsync();

        string? temporaryFile = null;

        try
        {
            if (
                isAdmin
                    ? adminRuntime!.Helper.HasExited
                    : runtime!.Process.HasExited
            )
            {
                return;
            }

            var record = new CommandRecord
            {
                Command = command,
                Status = "正在执行",
                CreatedAt = DateTime.Now
            };

            session.Records.Add(record);

            RecordsItems.ItemsSource = session.Records;

            CommandInput.Clear();

            var pending = new PendingRun
            {
                Marker = "__CMD_MANAGER_END_" +
                    Guid.NewGuid().ToString("N") +
                    "__",

                Record = record,
                Stopwatch = Stopwatch.StartNew()
            };

            if (isAdmin)
                adminRuntime!.Pending = pending;
            else
                runtime!.Pending = pending;

            // 每条命令使用独立批处理文件。
            // CALL 保留当前 CMD 会话的目录和环境变量。
            string script =
                "@echo off\r\n" +
                command.TrimEnd('\r', '\n') +
                "\r\n" +
                "@echo " + pending.Marker +
                "\r\n";

            string encoded = Convert.ToBase64String(
                Encoding.UTF8.GetBytes(script)
            );

            if (isAdmin)
            {
                await adminRuntime!.Writer.WriteLineAsync(
                    "RUN|" + encoded
                );

                await adminRuntime.Writer.FlushAsync();
            }
            else
            {
                temporaryFile = Path.Combine(
                    Path.GetTempPath(),
                    "CMDEnhancedManager_" +
                    Guid.NewGuid().ToString("N") +
                    ".cmd"
                );

                File.WriteAllText(
                    temporaryFile,
                    script,
                    new UTF8Encoding(false)
                );

                runtime!.Process.StandardInput.WriteLine(
                    "call \"" + temporaryFile + "\""
                );

                runtime.Process.StandardInput.Flush();
            }

            await pending.Completion.Task;

            if (isAdmin)
                adminRuntime!.Pending = null;
            else
                runtime!.Pending = null;

            RefreshView();
            SaveHistory();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"CMD 命令执行失败：\n{ex.Message}",
                "执行错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
        finally
        {
            if (temporaryFile != null)
            {
                try
                {
                    if (File.Exists(temporaryFile))
                        File.Delete(temporaryFile);
                }
                catch
                {
                }
            }

            gate.Release();
        }
    }

    private void StopTask_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedTask == null)
            return;

        if (
            _adminRuntimes.TryGetValue(
                _selectedTask,
                out var adminRuntime
            )
        )
        {
            try
            {
                if (!adminRuntime.Helper.HasExited)
                    adminRuntime.Helper.Kill(true);
            }
            catch
            {
            }

            _selectedTask.Status = "正在结束";
            return;
        }

        if (!_runtimes.TryGetValue(_selectedTask, out var runtime))
        {
            _selectedTask.Status = "已结束";
            _selectedTask.EndedAt ??= DateTime.Now;

            SaveHistory();
            return;
        }

        try
        {
            if (!runtime.Process.HasExited)
                runtime.Process.Kill(true);

            _selectedTask.Status = "正在结束";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"结束进程失败：\n{ex.Message}"
            );
        }
    }

    private void CloseTask_Click(
        object sender,
        RoutedEventArgs e)
    {
        CloseSelectedTasks();
    }

    private void TaskList_PreviewKeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (
            e.Key == Key.A &&
            Keyboard.Modifiers == ModifierKeys.Shift
        )
        {
            TaskList.SelectAll();
            e.Handled = true;
        }
    }

    private void TaskList_PreviewMouseRightButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;

        var item = ItemsControl.ContainerFromElement(
            TaskList,
            source
        ) as ListBoxItem;

        if (item == null)
            return;

        if (!TaskList.SelectedItems.Contains(item.DataContext))
        {
            TaskList.SelectedItems.Clear();
            item.IsSelected = true;
        }

        item.Focus();
    }

    private void TaskList_ContextMenuOpening(
        object sender,
        ContextMenuEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;

        var item = ItemsControl.ContainerFromElement(
            TaskList,
            source
        ) as ListBoxItem;

        if (item?.ContextMenu is not ContextMenu menu)
            return;

        var renameItem = menu.Items
            .OfType<MenuItem>()
            .FirstOrDefault(x =>
                x.Header?.ToString()?.StartsWith("重命名任务") == true
            );

        var closeItem = menu.Items
            .OfType<MenuItem>()
            .FirstOrDefault(x =>
                x.Header?.ToString()?.StartsWith("结束进程并移除任务") == true
            );

        if (renameItem != null)
        {
            renameItem.Click -= ContextRenameTask_Click;
            renameItem.Click += ContextRenameTask_Click;
        }

        if (closeItem != null)
        {
            closeItem.Click -= ContextCloseTask_Click;
            closeItem.Click += ContextCloseTask_Click;
        }
    }

    private TaskSession? GetContextTask(object sender)
    {
        if (
            sender is MenuItem menu &&
            menu.Parent is ContextMenu context &&
            context.PlacementTarget is ListBoxItem item
        )
        {
            return item.DataContext as TaskSession;
        }

        return TaskList.SelectedItem as TaskSession;
    }

    private void ContextRenameTask_Click(
        object sender,
        RoutedEventArgs e)
    {
        var task = GetContextTask(sender);

        if (task == null)
            return;

        TaskList.SelectedItems.Clear();
        TaskList.SelectedItem = task;

        TaskNameBox.Text = task.Name;
        TaskNameBox.Focus();
        TaskNameBox.SelectAll();
    }

    private void ContextCloseTask_Click(
        object sender,
        RoutedEventArgs e)
    {
        var task = GetContextTask(sender);

        if (task == null)
            return;

        if (TaskList.SelectedItems.Contains(task))
            CloseSelectedTasks();
        else
            CloseAndRemoveTask(task);
    }

    private void CloseSelectedTasks()
    {
        var selectedTasks = TaskList.SelectedItems
            .OfType<TaskSession>()
            .ToList();

        if (selectedTasks.Count == 0 && _selectedTask != null)
            selectedTasks.Add(_selectedTask);

        if (selectedTasks.Count == 0)
            return;

        int successCount = 0;
        int failureCount = 0;

        foreach (var task in selectedTasks)
        {
            if (CloseAndRemoveTask(task, false))
                successCount++;
            else
                failureCount++;
        }

        SaveHistory();
        RefreshView();
        RefreshSelectedTask();

        if (failureCount > 0)
        {
            MessageBox.Show(
                $"批量关闭完成。\n成功移除：{successCount} 个任务\n关闭失败：{failureCount} 个任务\n\n关闭失败的任务已保留在列表中。",
                "批量关闭结果",
                MessageBoxButton.OK,
                MessageBoxImage.Warning
            );
        }
    }

    private bool CloseAndRemoveTask(
        TaskSession? task,
        bool refresh = true)
    {
        if (task == null)
            return false;

        try
        {
            if (_adminRuntimes.TryGetValue(task, out var adminRuntime))
            {
                if (!adminRuntime.Helper.HasExited)
                    adminRuntime.Helper.Kill(true);

                _adminRuntimes.Remove(task);
            }

            if (_runtimes.TryGetValue(task, out var runtime))
            {
                if (!runtime.Process.HasExited)
                    runtime.Process.Kill(true);

                _runtimes.Remove(task);

                try
                {
                    runtime.Process.Dispose();
                }
                catch
                {
                }

                try
                {
    
                }
                catch
                {
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "关闭任务进程失败：\n" + ex.Message,
                "关闭任务",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );

            return false;
        }

        task.Status = "已关闭";
        task.ProcessId = 0;
        task.EndedAt ??= DateTime.Now;

        task.PropertyChanged -= SessionChanged;

        _sessions.Remove(task);

        if (_selectedTask == task)
            _selectedTask = null;

        if (refresh)
        {
            SaveHistory();
            RefreshView();
            RefreshSelectedTask();
        }

        return true;
    }

    private void TaskList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_sessionsViewUpdate || _selectionSync)
            return;

        _selectionSync = true;

        if (HistoryList != null)
            HistoryList.SelectedItem = null;

        _selectedTask = TaskList.SelectedItem as TaskSession;

        _selectionSync = false;

        RefreshSelectedTask();
    }

    private void HistoryList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_sessionsViewUpdate || _selectionSync)
            return;

        _selectionSync = true;

        TaskList.SelectedItems.Clear();

        _selectedTask = HistoryList.SelectedItem as TaskSession;

        _selectionSync = false;

        RefreshSelectedTask();
    }

    private void RefreshSelectedTask()
    {
        if (_selectedTask == null)
        {
            TaskNameBox.Text = "";
            PidText.Text = "--";
            StatusText.Text = "未选择";
            ElapsedText.Text = "00:00:00";

            RecordsItems.ItemsSource = null;

            if (FoldAllRecordsButton != null)
            {
                FoldAllRecordsButton.Content = "全部折叠";
                FoldAllRecordsButton.IsEnabled = false;
            }

            return;
        }

        TaskNameBox.Text = _selectedTask.Name;

        PidText.Text = _selectedTask.ProcessId > 0
            ? _selectedTask.ProcessId.ToString()
            : "--";

        StatusText.Text = _selectedTask.Status;

        RecordsItems.ItemsSource = _selectedTask.Records;

        if (FoldAllRecordsButton != null)
        {
            FoldAllRecordsButton.IsEnabled =
                _selectedTask.Records.Count > 0;

            FoldAllRecordsButton.Content =
                _selectedTask.Records.Any(r => !r.IsExpanded)
                    ? "全部展开"
                    : "全部折叠";
        }

        UpdateElapsed();
    }

    private void TaskNameBox_LostFocus(
        object sender,
        RoutedEventArgs e)
    {
        RenameSelectedTask();
    }

    private void TaskNameBox_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            RenameSelectedTask();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void RenameSelectedTask()
    {
        if (
            _selectedTask != null &&
            !string.IsNullOrWhiteSpace(TaskNameBox.Text)
        )
        {
            _selectedTask.Name = TaskNameBox.Text.Trim();

            SaveHistory();
            RefreshView();
        }
    }

    private void ClearInput_Click(
        object sender,
        RoutedEventArgs e)
    {
        CommandInput.Clear();
        CommandInput.Focus();
    }

    private async void CommandInput_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (
            e.Key == Key.Enter &&
            Keyboard.Modifiers == ModifierKeys.Control
        )
        {
            e.Handled = true;
            await RunCommandAsync();
        }
    }

    private void CopyCommand_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (GetRecord(sender) is { } record)
            Clipboard.SetText(record.Command);
    }

    private void CopyOutput_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (GetRecord(sender) is { } record)
            Clipboard.SetText(record.Output ?? "");
    }

    private void CopyAll_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (GetRecord(sender) is { } record)
        {
            Clipboard.SetText(
                "命令：\r\n" +
                record.Command +
                "\r\n\r\n输出：\r\n" +
                record.Output
            );
        }
    }

    private void FoldAllRecords_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedTask == null ||
            _selectedTask.Records.Count == 0)
        {
            return;
        }

        bool expandAll =
            _selectedTask.Records.Any(r => !r.IsExpanded);

        foreach (var record in _selectedTask.Records)
            record.IsExpanded = expandAll;

        FoldAllRecordsButton.Content =
            expandAll ? "全部折叠" : "全部展开";

        SaveHistory();
    }

    private void ScrollSetting_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (!_loading)
            SaveSettings();
    }

    private static CommandRecord? GetRecord(object sender)
    {
        return (sender as FrameworkElement)?.DataContext
            as CommandRecord;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        UpdateElapsed();
    }

    private void UpdateElapsed()
    {
        if (_selectedTask?.StartedAt == null)
        {
            ElapsedText.Text = "00:00:00";
            return;
        }

        var span =
            (_selectedTask.EndedAt ?? DateTime.Now) -
            _selectedTask.StartedAt.Value;

        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;

        ElapsedText.Text = span.ToString(@"hh\:mm\:ss");
    }

    private void PinTask_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_selectedTask != null)
        {
            _selectedTask.IsPinned = !_selectedTask.IsPinned;

            SaveHistory();
            RefreshView();
        }
    }

    private void DeleteHistory_Click(
        object sender,
        RoutedEventArgs e)
    {
        var targets = _sessions
            .Where(s => s.IsHistory && s != _selectedTask)
            .ToList();

        foreach (var session in targets)
        {
            session.PropertyChanged -= SessionChanged;
            _sessions.Remove(session);
        }

        if (_selectedTask?.IsHistory == true)
        {
            var session = _selectedTask;

            _selectedTask = null;

            session.PropertyChanged -= SessionChanged;
            _sessions.Remove(session);

            RefreshSelectedTask();
        }

        SaveHistory();
        RefreshView();
    }

    private void Direction_Click(
        object sender,
        RoutedEventArgs e)
    {
        _descending = !_descending;

        DirectionButton.Content = _descending
            ? "降序"
            : "升序";

        RefreshView();
        SaveSettings();
    }

    private void FilterChanged(
        object sender,
        RoutedEventArgs e)
    {
        if (!_loading)
            RefreshView();
    }

    private void SortChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_loading)
        {
            RefreshView();
            SaveSettings();
        }
    }

    private void RefreshView()
    {
        if (TaskList == null || HistoryList == null)
            return;

        string q = SearchBox?.Text?.Trim() ?? "";

        int perm = PermissionFilter?.SelectedIndex ?? 0;
        int status = StatusFilter?.SelectedIndex ?? 0;
        int sort = SortBox?.SelectedIndex ?? 1;

        IEnumerable<TaskSession> data = _sessions;

        if (perm == 1)
            data = data.Where(s => !s.IsAdmin);
        else if (perm == 2)
            data = data.Where(s => s.IsAdmin);

        if (status == 1)
        {
            data = data.Where(s =>
                !s.IsHistory &&
                (
                    s.Status == "运行中" ||
                    s.Status == "管理员运行中" ||
                    s.Status == "正在启动" ||
                    s.Status == "正在结束"
                )
            );
        }
        else if (status == 2)
        {
            data = data.Where(s =>
                s.IsHistory ||
                s.Status == "已结束" ||
                s.Status == "未启动" ||
                s.Status == "已关闭" ||
                s.Status == "历史记录"
            );
        }
        else if (status == 3)
        {
            data = data.Where(s =>
                s.Status.Contains("异常") ||
                s.Status.Contains("失败")
            );
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            data = data.Where(s =>
                s.Name.Contains(
                    q,
                    StringComparison.OrdinalIgnoreCase
                ) ||
                s.ProcessId.ToString().Contains(q) ||
                s.Records.Any(r =>
                    r.Command.Contains(
                        q,
                        StringComparison.OrdinalIgnoreCase
                    ) ||
                    r.Output.Contains(
                        q,
                        StringComparison.OrdinalIgnoreCase
                    ) ||
                    r.Status.Contains(
                        q,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            );
        }

        IOrderedEnumerable<TaskSession> ordered =
            data.OrderByDescending(s => s.IsPinned);

        Func<TaskSession, object> key = sort switch
        {
            0 => s => s.CreatedAt,
            1 => s => s.LastActivity,
            2 => s => s.Name,
            3 => s => s.ProcessId,
            4 => s => s.Status,
            5 => s => s.RuntimeSeconds,
            6 => s => s.CommandCount,
            7 => s => s.LastCommand,
            8 => s => s.OutputSize,
            9 => s => s.IsAdmin,
            _ => s => s.LastActivity
        };

        var sorted = _descending
            ? ordered.ThenByDescending(key)
            : ordered.ThenBy(key);

        var visible = sorted.ToList();

        var visibleTasks = visible
            .Where(s => !s.IsHistory)
            .ToList();

        var visibleHistory = visible
            .Where(s => s.IsHistory)
            .ToList();

        var selectedItems = TaskList.SelectedItems
            .OfType<TaskSession>()
            .ToList();

        var selectedTask =
            TaskList.SelectedItem as TaskSession ??
            HistoryList.SelectedItem as TaskSession ??
            _selectedTask;

        if (
            selectedTask != null &&
            !selectedTask.IsHistory &&
            visibleTasks.Contains(selectedTask) &&
            !selectedItems.Contains(selectedTask)
        )
        {
            selectedItems.Add(selectedTask);
        }

        _sessionsViewUpdate = true;

        try
        {
            TaskList.ItemsSource = visibleTasks;
            HistoryList.ItemsSource = visibleHistory;

            TaskList.SelectedItems.Clear();
            HistoryList.SelectedItem = null;

            foreach (
                var task in selectedItems.Where(
                    t => t != selectedTask &&
                         visibleTasks.Contains(t)
                )
            )
            {
                TaskList.SelectedItems.Add(task);
            }

            if (
                selectedTask != null &&
                selectedTask.IsHistory &&
                visibleHistory.Contains(selectedTask)
            )
            {
                HistoryList.SelectedItem = selectedTask;
                _selectedTask = selectedTask;
            }
            else if (
                selectedTask != null &&
                visibleTasks.Contains(selectedTask)
            )
            {
                TaskList.SelectedItems.Add(selectedTask);
                _selectedTask = selectedTask;
            }
            else
            {
                _selectedTask = null;
            }
        }
        finally
        {
            _sessionsViewUpdate = false;
        }

        RefreshSelectedTask();
    }

    private void SessionChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (_sessionsViewUpdate)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            RefreshView();
            SaveHistory();
        });
    }

    private void LoadSettings()
    {
        _loading = true;

        try
        {
            if (File.Exists(SettingsPath))
            {
                var settings =
                    JsonSerializer.Deserialize<SettingsData>(
                        File.ReadAllText(SettingsPath)
                    );

                if (settings != null)
                {
                    SortBox.SelectedIndex =
                        Math.Clamp(settings.SortIndex, 0, 9);

                    _descending = settings.Descending;

                    DirectionButton.Content =
                        _descending ? "降序" : "升序";

                    AutoScrollRecordsCheckBox.IsChecked =
                        settings.AutoScrollRecords;

                    AutoScrollOutputCheckBox.IsChecked =
                        settings.AutoScrollOutput;
                }
            }
        }
        catch
        {
        }
        finally
        {
            _loading = false;
        }
    }

    private void SaveSettings()
    {
        try
        {
            File.WriteAllText(
                SettingsPath,
                JsonSerializer.Serialize(
                    new SettingsData
                    {
                        SortIndex = SortBox.SelectedIndex,
                        Descending = _descending,

                        AutoScrollRecords =
                            AutoScrollRecordsCheckBox?.IsChecked == true,

                        AutoScrollOutput =
                            AutoScrollOutputCheckBox?.IsChecked == true
                    },
                    JsonOptions
                ),
                new UTF8Encoding(false)
            );
        }
        catch
        {
        }
    }

    private void LoadHistory()
    {
        try
        {
            if (!File.Exists(HistoryPath))
                return;

            var list =
                JsonSerializer.Deserialize<List<TaskSession>>(
                    File.ReadAllText(HistoryPath),
                    JsonOptions
                );

            if (list == null)
                return;

            foreach (var session in list)
            {
                session.ProcessId = 0;
                session.IsHistory = true;

                if (
                    session.Status == "运行中" ||
                    session.Status == "管理员运行中" ||
                    session.Status == "正在启动" ||
                    session.Status == "正在结束"
                )
                {
                    session.Status = "历史记录";
                }

                session.EndedAt ??=
                    session.StartedAt == null
                        ? null
                        : DateTime.Now;

                AddSession(session);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "读取历史记录失败：" + ex.Message
            );
        }
    }

    // 在 UI 线程复制稳定快照。
    // 后台线程不直接读取 WPF 绑定对象。
    private List<TaskSession> CreateHistorySnapshot()
    {
        return _sessions.Select(s => new TaskSession
        {
            Id = s.Id,
            Name = s.Name,
            ProcessId = s.ProcessId,
            Status = s.Status,
            CreatedAt = s.CreatedAt,
            StartedAt = s.StartedAt,
            EndedAt = s.EndedAt,
            IsPinned = s.IsPinned,
            IsAdmin = s.IsAdmin,
            IsHistory = s.IsHistory,

            Records = new ObservableCollection<CommandRecord>(
                s.Records.Select(r => new CommandRecord
                {
                    Id = r.Id,
                    Command = r.Command,
                    Output = r.Output,
                    Status = r.Status,
                    Duration = r.Duration,
                    IsExpanded = r.IsExpanded,
                    CreatedAt = r.CreatedAt
                })
            )
        }).ToList();
    }

    // 历史记录异步保存入口。
    private void SaveHistory()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(SaveHistory)
            );

            return;
        }

        try
        {
            // UI 线程只负责创建快照。
            var snapshot = CreateHistorySnapshot();

            lock (_historySaveSync)
            {
                // 按顺序保存，避免旧快照覆盖新快照。
                _historySaveTask = SaveHistoryInSequenceAsync(
                    _historySaveTask,
                    snapshot
                );
            }

            SaveSettings();
        }
        catch
        {
            // 保存失败不阻塞界面。
        }
    }

    // 后台顺序保存历史记录。
    private async Task SaveHistoryInSequenceAsync(
        Task previous,
        List<TaskSession> snapshot)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch
        {
            // 前一次保存失败，不影响后续保存。
        }

        try
        {
            string json = await Task.Run(
                () => JsonSerializer.Serialize(
                    snapshot,
                    JsonOptions
                )
            ).ConfigureAwait(false);

            await File.WriteAllTextAsync(
                HistoryPath,
                json,
                new UTF8Encoding(false)
            ).ConfigureAwait(false);
        }
        catch
        {
            // 后台保存异常不能导致 UI 假死。
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    protected override void OnClosed(EventArgs e)
    {
        _timer?.Stop();

        // 关闭前先排队保存最后一份历史记录。
        SaveHistory();

        Task saveTask;

        lock (_historySaveSync)
        {
            saveTask = _historySaveTask;
        }

        // 等待后台历史记录写入完成。
        try
        {
            saveTask.GetAwaiter().GetResult();
        }
        catch
        {
        }

        foreach (var runtime in _runtimes.Values)
        {
            try
            {
                if (!runtime.Process.HasExited)
                    runtime.Process.Kill(true);

                runtime.Process.Dispose();

            }
            catch
            {
            }
        }

        foreach (var runtime in _adminRuntimes.Values)
        {
            try
            {
                if (!runtime.Helper.HasExited)
                    runtime.Helper.Kill(true);

                runtime.Dispose();
            }
            catch
            {
            }
        }

        base.OnClosed(e);
    }

    private sealed class AdminSessionRuntime : IDisposable
    {
        public Process Helper { get; }

        public NamedPipeServerStream Pipe { get; }

        public StreamReader Reader { get; }

        public StreamWriter Writer { get; }

        public SemaphoreSlim Gate { get; } = new(1, 1);

        public PendingRun? Pending { get; set; }

        public AdminSessionRuntime(
            Process helper,
            NamedPipeServerStream pipe)
        {
            Helper = helper;
            Pipe = pipe;

            Reader = new StreamReader(
                pipe,
                new UTF8Encoding(false),
                false,
                4096,
                true
            );

            Writer = new StreamWriter(
                pipe,
                new UTF8Encoding(false),
                4096,
                true
            )
            {
                AutoFlush = true
            };
        }

        public void Dispose()
        {
            try
            {
                Reader.Dispose();
                Writer.Dispose();
                Pipe.Dispose();
                Helper.Dispose();

            }
            catch
            {
            }
        }
    }

    private sealed class SettingsData
    {
        public int SortIndex { get; set; } = 1;

        public bool Descending { get; set; } = true;

        public bool AutoScrollRecords { get; set; } = true;

        public bool AutoScrollOutput { get; set; } = true;
    }

    private sealed class SessionRuntime(Process process)
    {
        public Process Process { get; } = process;

        public SemaphoreSlim Gate { get; } = new(1, 1);

        public PendingRun? Pending { get; set; }
    }

    private sealed class PendingRun
    {
        public string Marker { get; set; } = "";

        public CommandRecord Record { get; set; } = null!;

        public StringBuilder Output { get; } = new();

        public object OutputLock { get; } = new();

        public Stopwatch Stopwatch { get; set; } = null!;

        public int Completed;

        public TaskCompletionSource<bool> Completion { get; } =
            new(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
    }
}