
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
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PowerShellEnhancedManager;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<TaskSession> _sessions = new();
    private readonly Dictionary<TaskSession, SessionRuntime> _runtimes = new();
    private readonly Dictionary<TaskSession, AdminSessionRuntime> _adminRuntimes = new();

    private DispatcherTimer? _timer;
    private DispatcherTimer? _outputFlushTimer;

    private readonly ConcurrentDictionary<PendingRun, byte> _pendingOutputFlushes = new();

    private readonly object _historySaveSync = new();
    private Task _historySaveTask = Task.CompletedTask;

    private bool _sessionRefreshPending;

    private readonly string _dataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private string HistoryPath => Path.Combine(_dataDir, "history.json");
    private string SettingsPath => Path.Combine(_dataDir, "settings.json");

    private TaskSession? _selectedTask;
    private bool _loading;
    private bool _descending = true;
    private bool _selectionSync;
    private bool _sessionsViewUpdate;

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

        foreach (var s in _sessions)
            s.PropertyChanged += SessionChanged;

        RefreshView();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += (_, _) => UpdateElapsed();
        _timer.Start();

        // UI 定时器只负责追加新文本，不复制整个输出字符串。
        _outputFlushTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _outputFlushTimer.Tick += (_, _) => FlushPendingOutputs();
        _outputFlushTimer.Start();
    }

    // Match the proven desktop-app pattern: read the icon embedded in this EXE
    // and explicitly assign it to the actual top-level window. Keep the XAML icon
    // as a fallback if Windows cannot extract the executable resource.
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

    // 每次最多从队列取出一批新增文本。
    // 完整输出始终保存在 PendingRun.Output 中。
    private void FlushPendingOutputs()
    {
        if (_pendingOutputFlushes.IsEmpty)
            return;

        foreach (var pending in _pendingOutputFlushes.Keys)
        {
            if (Volatile.Read(ref pending.Completed) != 0)
            {
                _pendingOutputFlushes.TryRemove(pending, out _);
                continue;
            }

            string chunk = pending.TakeUiChunk(64 * 1024);

            if (!string.IsNullOrEmpty(chunk))
                AppendOutputChunk(pending.Record, chunk);
        }
    }

    private void CommandInput_Delete_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = CommandInput != null && CommandInput.SelectionLength > 0;
        e.Handled = true;
    }

    private void CommandInput_Delete_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (CommandInput == null || CommandInput.SelectionLength <= 0)
            return;

        int selectionStart = CommandInput.SelectionStart;

        CommandInput.SelectedText = string.Empty;
        CommandInput.CaretIndex = selectionStart;
        CommandInput.Focus();

        e.Handled = true;
    }

    private void NewTask_Click(object sender, RoutedEventArgs e) => CreateTask();

    private async void AdminTask_Click(object sender, RoutedEventArgs e)
    {
        NamedPipeServerStream? pipe = null;
        Process? helper = null;

        try
        {
            string pipeName = "PSManager_" + Guid.NewGuid().ToString("N");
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
                ?? throw new InvalidOperationException("无法启动管理员助手进程。");

            await pipe.WaitForConnectionAsync();

            var runtime = new AdminSessionRuntime(helper, pipe);

            var session = new TaskSession
            {
                Name = "管理员 PowerShell 任务",
                IsAdmin = true,
                IsHistory = false,
                Status = "管理员运行中",
                StartedAt = DateTime.Now
            };

            AddSession(session);
            _adminRuntimes[session] = runtime;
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
            try { helper?.Kill(true); } catch { }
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

                if (line.StartsWith("PID|", StringComparison.Ordinal) &&
                    int.TryParse(line[4..], out int pid))
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        session.ProcessId = pid;
                        session.Status = "管理员运行中";
                        SaveHistory();
                    });
                }
                else if (line.StartsWith("OUT|", StringComparison.Ordinal))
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
                CompletePending(runtime, "管理员会话连接中断：" + ex.Message);
        }
        finally
        {
            await Dispatcher.InvokeAsync(() =>
            {
                session.Status = "已结束";
                session.EndedAt = DateTime.Now;
                session.ProcessId = 0;
                session.IsHistory = true;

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
            Name = $"PowerShell 任务 {_sessions.Count + 1}",
            Status = "正在启动"
        };

        AddSession(session);
        TaskList.SelectedItem = session;
        StartPowerShell(session);
    }

    private void AddSession(TaskSession s)
    {
        s.PropertyChanged += SessionChanged;
        _sessions.Add(s);
    }

    private void StartPowerShell(TaskSession session)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "WindowsPowerShell",
                    "v1.0",
                    "powershell.exe"
                ),
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var p = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true
            };

            var rt = new SessionRuntime(p);

            p.OutputDataReceived += (_, a) =>
            {
                if (a.Data != null)
                    ReceiveOutput(rt, a.Data);
            };

            p.ErrorDataReceived += (_, a) =>
            {
                if (a.Data != null)
                    ReceiveOutput(rt, a.Data);
            };

            p.Exited += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                session.Status = "已结束";
                session.EndedAt ??= DateTime.Now;
                session.ProcessId = 0;
                session.IsHistory = true;

                if (rt.Pending != null)
                    CompletePending(rt, "PowerShell 进程已退出。");

                RefreshSelectedTask();
                RefreshView();
                SaveHistory();
            });

            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            p.StandardInput.WriteLine(
                "[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false); " +
                "[Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false); " +
                "$OutputEncoding = [System.Text.UTF8Encoding]::new($false)"
            );

            p.StandardInput.Flush();

            session.ProcessId = p.Id;
            session.StartedAt = DateTime.Now;
            session.EndedAt = null;
            session.Status = "运行中";
            session.IsHistory = false;

            _runtimes[session] = rt;

            RefreshSelectedTask();
            SaveHistory();
        }
        catch (Exception ex)
        {
            session.Status = "异常";
            session.EndedAt = DateTime.Now;

            MessageBox.Show(
                $"无法启动 PowerShell：\n{ex.Message}",
                "启动错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
    }

    // 后台线程只收集数据，不操作 WPF 控件。
    private void ReceiveOutput(SessionRuntime rt, string line)
    {
        var pending = rt.Pending;

        if (pending == null)
            return;

        if (line == pending.Marker)
        {
            CompletePending(rt, null);
            return;
        }

        lock (pending.OutputLock)
        {
            if (pending.Completed != 0)
                return;

            pending.Output.AppendLine(line);
            pending.UiChunks.Enqueue(line + Environment.NewLine);
        }

        _pendingOutputFlushes.TryAdd(pending, 0);
    }

    private void ReceiveOutput(AdminSessionRuntime rt, string line)
    {
        var pending = rt.Pending;

        if (pending == null)
            return;

        if (line == pending.Marker)
        {
            CompletePending(rt, null);
            return;
        }

        lock (pending.OutputLock)
        {
            if (pending.Completed != 0)
                return;

            pending.Output.AppendLine(line);
            pending.UiChunks.Enqueue(line + Environment.NewLine);
        }

        _pendingOutputFlushes.TryAdd(pending, 0);
    }

    private void CompletePending(AdminSessionRuntime rt, string? error)
    {
        var p = rt.Pending;

        if (p == null || Interlocked.Exchange(ref p.Completed, 1) != 0)
            return;

        p.Stopwatch.Stop();

        string output;
        string remainingChunk;

        lock (p.OutputLock)
        {
            output = p.Output.ToString();
            remainingChunk = p.TakeAllUiChunksLocked();
        }

        if (!string.IsNullOrEmpty(error))
            output += Environment.NewLine + "[错误] " + error;

        _pendingOutputFlushes.TryRemove(p, out _);

        Dispatcher.BeginInvoke(() =>
        {
            if (!string.IsNullOrEmpty(remainingChunk))
                AppendOutputChunk(p.Record, remainingChunk);

            FinalizePendingRecord(p, output, error);
        });
    }

    private void CompletePending(SessionRuntime rt, string? error)
    {
        var p = rt.Pending;

        if (p == null || Interlocked.Exchange(ref p.Completed, 1) != 0)
            return;

        p.Stopwatch.Stop();

        string output;
        string remainingChunk;

        lock (p.OutputLock)
        {
            output = p.Output.ToString();
            remainingChunk = p.TakeAllUiChunksLocked();
        }

        if (!string.IsNullOrEmpty(error))
            output += Environment.NewLine + "[错误] " + error;

        _pendingOutputFlushes.TryRemove(p, out _);

        Dispatcher.BeginInvoke(() =>
        {
            if (!string.IsNullOrEmpty(remainingChunk))
                AppendOutputChunk(p.Record, remainingChunk);

            FinalizePendingRecord(p, output, error);
        });
    }

    private void FinalizePendingRecord(
        PendingRun p,
        string output,
        string? error)
    {
        int blanks =
            BlankLinesBox.SelectedItem is ComboBoxItem item &&
            int.TryParse(item.Content?.ToString(), out var n)
                ? n
                : 0;

        output = output.TrimEnd('\r', '\n') +
                 string.Concat(Enumerable.Repeat(Environment.NewLine, blanks));

        p.Record.Output = output;
        p.Record.Duration = p.Stopwatch.Elapsed.ToString(@"hh\:mm\:ss\.fff");
        p.Record.Status = error == null ? "执行完成" : "执行异常";

        p.Completion.TrySetResult(true);

        SaveHistory();
        RefreshView();
    }

    private async void RunCommand_Click(object sender, RoutedEventArgs e)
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

        bool isAdmin = _adminRuntimes.TryGetValue(session, out var adminRt);
        _runtimes.TryGetValue(session, out var rt);

        if ((!isAdmin && (rt == null || rt.Process.HasExited)) ||
            (isAdmin && (adminRt == null || adminRt.Helper.HasExited)))
        {
            MessageBox.Show("当前任务没有运行中的 PowerShell 进程。请新建任务。");
            return;
        }

        var gate = isAdmin ? adminRt!.Gate : rt!.Gate;

        await gate.WaitAsync();

        try
        {
            if (isAdmin ? adminRt!.Helper.HasExited : rt!.Process.HasExited)
                return;

            var rec = new CommandRecord
            {
                Command = command,
                Status = "正在执行",
                CreatedAt = DateTime.Now
            };

            session.Records.Add(rec);
            RecordsItems.ItemsSource = session.Records;
            CommandInput.Clear();

            var pending = new PendingRun
            {
                Marker = "__PS_MANAGER_END_" + Guid.NewGuid().ToString("N") + "__",
                Record = rec,
                Stopwatch = Stopwatch.StartNew()
            };

            if (isAdmin)
                adminRt!.Pending = pending;
            else
                rt!.Pending = pending;

            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(command));

            string script =
                "try { Invoke-Expression ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('" +
                b64 +
                "'))) 2>&1 | Out-String -Width 4096 | Write-Output } " +
                "catch { $_ | Out-String | Write-Output }; Write-Output '" +
                pending.Marker +
                "'";

            if (isAdmin)
            {
                await adminRt!.Writer.WriteLineAsync(script);
                await adminRt.Writer.FlushAsync();
            }
            else
            {
                rt!.Process.StandardInput.WriteLine(script);
                rt!.Process.StandardInput.Flush();
            }

            await pending.Completion.Task;

            if (isAdmin)
                adminRt!.Pending = null;
            else
                rt!.Pending = null;

            RefreshView();
            SaveHistory();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"命令执行失败：\n{ex.Message}",
                "执行错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
        finally
        {
            gate.Release();
        }
    }

    private void StopTask_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTask == null)
            return;

        if (_adminRuntimes.TryGetValue(_selectedTask, out var adminRuntime))
        {
            try
            {
                if (!adminRuntime.Helper.HasExited)
                    adminRuntime.Helper.Kill(true);
            }
            catch { }

            _selectedTask.Status = "正在结束";
            return;
        }

        if (!_runtimes.TryGetValue(_selectedTask, out var rt))
        {
            _selectedTask.Status = "已结束";
            _selectedTask.EndedAt ??= DateTime.Now;
            SaveHistory();
            return;
        }

        try
        {
            if (!rt.Process.HasExited)
                rt.Process.Kill(true);

            _selectedTask.Status = "正在结束";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"结束进程失败：\n{ex.Message}");
        }
    }

    private void CloseTask_Click(object sender, RoutedEventArgs e)
    {
        CloseSelectedTasks();
    }

    private void TaskList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Shift)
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

        var item = ItemsControl.ContainerFromElement(TaskList, source) as ListBoxItem;

        if (item == null)
            return;

        if (!TaskList.SelectedItems.Contains(item.DataContext))
        {
            TaskList.SelectedItems.Clear();
            item.IsSelected = true;
        }

        item.Focus();
    }

    private void TaskList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
            return;

        var item = ItemsControl.ContainerFromElement(TaskList, source) as ListBoxItem;

        if (item?.ContextMenu is not ContextMenu menu)
            return;

        var renameItem = menu.Items
            .OfType<MenuItem>()
            .FirstOrDefault(x => x.Header?.ToString().StartsWith("重命名任务") == true);

        var closeItem = menu.Items
            .OfType<MenuItem>()
            .FirstOrDefault(x => x.Header?.ToString().StartsWith("结束进程并移除任务") == true);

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
        if (sender is MenuItem menu &&
            menu.Parent is ContextMenu context &&
            context.PlacementTarget is ListBoxItem item)
        {
            return item.DataContext as TaskSession;
        }

        return TaskList.SelectedItem as TaskSession;
    }

    private void ContextRenameTask_Click(object sender, RoutedEventArgs e)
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

    private void ContextCloseTask_Click(object sender, RoutedEventArgs e)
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

    private bool CloseAndRemoveTask(TaskSession? task, bool refresh = true)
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

                try { runtime.Process.Dispose(); } catch { }
                try { runtime.Gate.Dispose(); } catch { }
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

    private void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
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

    private void HistoryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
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
            return;
        }

        TaskNameBox.Text = _selectedTask.Name;
        PidText.Text = _selectedTask.ProcessId > 0
            ? _selectedTask.ProcessId.ToString()
            : "--";

        StatusText.Text = _selectedTask.Status;
        RecordsItems.ItemsSource = _selectedTask.Records;

        UpdateElapsed();
    }

    private void TaskNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        RenameSelectedTask();
    }

    private void TaskNameBox_KeyDown(object sender, KeyEventArgs e)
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
        if (_selectedTask != null &&
            !string.IsNullOrWhiteSpace(TaskNameBox.Text))
        {
            _selectedTask.Name = TaskNameBox.Text.Trim();
            SaveHistory();
            RefreshView();
        }
    }

    private void ClearInput_Click(object sender, RoutedEventArgs e)
    {
        CommandInput.Clear();
        CommandInput.Focus();
    }

    private async void CommandInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            await RunCommandAsync();
        }
    }

    private void CopyCommand_Click(object sender, RoutedEventArgs e)
    {
        if (GetRecord(sender) is { } r)
            Clipboard.SetText(r.Command);
    }

    private void CopyOutput_Click(object sender, RoutedEventArgs e)
    {
        if (GetRecord(sender) is { } r)
            Clipboard.SetText(r.Output ?? "");
    }

    private void CopyAll_Click(object sender, RoutedEventArgs e)
    {
        if (GetRecord(sender) is { } r)
            Clipboard.SetText("命令：\r\n" + r.Command + "\r\n\r\n输出：\r\n" + r.Output);
    }

    private static CommandRecord? GetRecord(object sender)
    {
        return (sender as FrameworkElement)?.DataContext as CommandRecord;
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

        var span = (_selectedTask.EndedAt ?? DateTime.Now) -
                   _selectedTask.StartedAt.Value;

        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;

        ElapsedText.Text = span.ToString(@"hh\:mm\:ss");
    }

    private void PinTask_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTask != null)
        {
            _selectedTask.IsPinned = !_selectedTask.IsPinned;
            SaveHistory();
            RefreshView();
        }
    }

    private void DeleteHistory_Click(object sender, RoutedEventArgs e)
    {
        var targets = _sessions
            .Where(s => s.IsHistory && s != _selectedTask)
            .ToList();

        foreach (var s in targets)
        {
            s.PropertyChanged -= SessionChanged;
            _sessions.Remove(s);
        }

        if (_selectedTask?.IsHistory == true)
        {
            var s = _selectedTask;
            _selectedTask = null;

            s.PropertyChanged -= SessionChanged;
            _sessions.Remove(s);

            RefreshSelectedTask();
        }

        SaveHistory();
        RefreshView();
    }

    private void Direction_Click(object sender, RoutedEventArgs e)
    {
        _descending = !_descending;
        DirectionButton.Content = _descending ? "降序" : "升序";

        RefreshView();
        SaveSettings();
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (!_loading)
            RefreshView();
    }

    private void SortChanged(object sender, SelectionChangedEventArgs e)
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
            data = data.Where(s => !s.IsHistory && s.Status == "运行中");
        else if (status == 2)
            data = data.Where(s =>
                s.IsHistory ||
                s.Status == "已结束" ||
                s.Status == "未启动" ||
                s.Status == "历史记录");
        else if (status == 3)
            data = data.Where(s =>
                s.Status.Contains("异常") ||
                s.Status.Contains("失败"));

        if (!string.IsNullOrWhiteSpace(q))
        {
            data = data.Where(s =>
                s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.ProcessId.ToString().Contains(q) ||
                s.Records.Any(r =>
                    r.Command.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    r.Output.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    r.Status.Contains(q, StringComparison.OrdinalIgnoreCase)));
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

        if (selectedTask != null &&
            !selectedTask.IsHistory &&
            visibleTasks.Contains(selectedTask) &&
            !selectedItems.Contains(selectedTask))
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

            foreach (var task in selectedItems.Where(
                t => t != selectedTask && visibleTasks.Contains(t)))
            {
                TaskList.SelectedItems.Add(task);
            }

            if (selectedTask != null &&
                selectedTask.IsHistory &&
                visibleHistory.Contains(selectedTask))
            {
                HistoryList.SelectedItem = selectedTask;
                _selectedTask = selectedTask;
            }
            else if (selectedTask != null &&
                     visibleTasks.Contains(selectedTask))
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

    // 合并同一轮属性变化产生的多次刷新请求。
    private void SessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_sessionsViewUpdate || _sessionRefreshPending)
            return;

        _sessionRefreshPending = true;

        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() =>
            {
                _sessionRefreshPending = false;

                if (_sessionsViewUpdate || !IsLoaded)
                    return;

                RefreshView();
                SaveHistory();
            })
        );
    }

    private void LoadSettings()
    {
        _loading = true;

        try
        {
            if (File.Exists(SettingsPath))
            {
                var x = JsonSerializer.Deserialize<SettingsData>(
                    File.ReadAllText(SettingsPath)
                );

                if (x != null)
                {
                    SortBox.SelectedIndex = Math.Clamp(x.SortIndex, 0, 9);
                    _descending = x.Descending;
                    DirectionButton.Content = _descending ? "降序" : "升序";
                }
            }
        }
        catch { }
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
                        Descending = _descending
                    },
                    JsonOptions
                ),
                new UTF8Encoding(false)
            );
        }
        catch { }
    }

    private void LoadHistory()
    {
        try
        {
            if (!File.Exists(HistoryPath))
                return;

            var list = JsonSerializer.Deserialize<List<TaskSession>>(
                File.ReadAllText(HistoryPath),
                JsonOptions
            );

            if (list == null)
                return;

            foreach (var s in list)
            {
                s.ProcessId = 0;
                s.IsHistory = true;

                if (s.Status == "运行中" || s.Status == "正在启动")
                    s.Status = "历史记录";

                s.EndedAt ??= s.StartedAt == null ? null : DateTime.Now;

                AddSession(s);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("读取历史记录失败：" + ex.Message);
        }
    }

    // 在 UI 线程复制稳定快照；序列化和磁盘写入放到后台。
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

    private void SaveHistory()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(SaveHistory));
            return;
        }

        try
        {
            var snapshot = CreateHistorySnapshot();

            lock (_historySaveSync)
            {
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
            // 前一次保存失败，不阻止后续保存。
        }

        try
        {
            string json = await Task.Run(
                () => JsonSerializer.Serialize(snapshot, JsonOptions)
            ).ConfigureAwait(false);

            await File.WriteAllTextAsync(
                HistoryPath,
                json,
                new UTF8Encoding(false)
            ).ConfigureAwait(false);
        }
        catch
        {
            // 不让后台保存异常导致 UI 假死。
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
        _outputFlushTimer?.Stop();

        // 关闭时先把当前尚未显示的输出批次追加到界面。
        FlushPendingOutputs();

        // 排队保存最后一份历史记录，并等待后台写入结束。
        SaveHistory();

        Task saveTask;

        lock (_historySaveSync)
            saveTask = _historySaveTask;

        try
        {
            saveTask.GetAwaiter().GetResult();
        }
        catch { }

        foreach (var rt in _runtimes.Values)
        {
            try
            {
                if (!rt.Process.HasExited)
                    rt.Process.Kill(true);

                rt.Process.Dispose();
                rt.Gate.Dispose();
            }
            catch { }
        }

        foreach (var p in _adminRuntimes.Values)
        {
            try
            {
                if (!p.Helper.HasExited)
                    p.Helper.Kill(true);

                p.Dispose();
            }
            catch { }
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

        public AdminSessionRuntime(Process helper, NamedPipeServerStream pipe)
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
                Gate.Dispose();
            }
            catch { }
        }
    }

    private sealed class SettingsData
    {
        public int SortIndex { get; set; } = 1;
        public bool Descending { get; set; } = true;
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
        public Queue<string> UiChunks { get; } = new();
        public object OutputLock { get; } = new();
        public Stopwatch Stopwatch { get; set; } = null!;
        public int Completed;

        public TaskCompletionSource<bool> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        // 每次最多取指定长度，避免一次把超大输出全部交给 UI。
        public string TakeUiChunk(int maxChars)
        {
            lock (OutputLock)
            {
                if (UiChunks.Count == 0)
                    return "";

                var builder = new StringBuilder();
                int limit = Math.Max(1, maxChars);

                while (UiChunks.Count > 0)
                {
                    string next = UiChunks.Peek();

                    if (builder.Length > 0 &&
                        builder.Length + next.Length > limit)
                    {
                        break;
                    }

                    UiChunks.Dequeue();
                    builder.Append(next);

                    if (builder.Length >= limit)
                        break;
                }

                return builder.ToString();
            }
        }

        // 调用者必须已经持有 OutputLock。
        public string TakeAllUiChunksLocked()
        {
            if (UiChunks.Count == 0)
                return "";

            var builder = new StringBuilder();

            while (UiChunks.Count > 0)
                builder.Append(UiChunks.Dequeue());

            return builder.ToString();
        }
    }
}
