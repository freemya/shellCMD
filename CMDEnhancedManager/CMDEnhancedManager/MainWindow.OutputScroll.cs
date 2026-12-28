
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CMDEnhancedManager;

public partial class MainWindow : Window
{
    private DispatcherTimer? _outputRefreshTimer;

    // 每个正在执行的命令，记录已经显示到 TextBox 的字符数。
    private readonly Dictionary<PendingRun, int> _visibleOutputLengths = new();

    // 正在执行的命令与其输出框之间的对应关系。
    private readonly Dictionary<PendingRun, TextBox> _pendingTextBoxes = new();

    // 一个命令记录可能对应多个已加载的输出框。
    private readonly Dictionary<CommandRecord, HashSet<TextBox>> _recordTextBoxes = new();

    // 每次刷新最多追加 64 KB。
    private const int MaxOutputCharsPerTick = 64 * 1024;

    static MainWindow()
    {
        EventManager.RegisterClassHandler(
            typeof(MainWindow),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler(MainWindow_OutputWindowLoaded));
    }

    private static void MainWindow_OutputWindowLoaded(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is MainWindow window)
            window.StartOutputRefreshTimer();
    }

    private void StartOutputRefreshTimer()
    {
        if (_outputRefreshTimer != null)
            return;

        _outputRefreshTimer = new DispatcherTimer(
            DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };

        _outputRefreshTimer.Tick += OutputRefreshTimer_Tick;
        _outputRefreshTimer.Start();

        Closed -= MainWindow_OutputWindowClosed;
        Closed += MainWindow_OutputWindowClosed;
    }

    private void MainWindow_OutputWindowClosed(
        object? sender,
        EventArgs e)
    {
        _outputRefreshTimer?.Stop();

        if (_outputRefreshTimer != null)
            _outputRefreshTimer.Tick -= OutputRefreshTimer_Tick;

        _outputRefreshTimer = null;

        foreach (var pair in _recordTextBoxes)
        {
            pair.Key.PropertyChanged -= CommandRecord_PropertyChanged;
        }

        _recordTextBoxes.Clear();
        _pendingTextBoxes.Clear();
        _visibleOutputLengths.Clear();
    }

    private void OutputRefreshTimer_Tick(
        object? sender,
        EventArgs e)
    {
        FlushPendingOutput();
    }

    /// <summary>
    /// 输出框加载时注册对应的 CommandRecord，
    /// 并初始化当前已经产生的输出。
    /// </summary>
    private void OutputTextBox_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not TextBox textBox)
            return;

        if (textBox.DataContext is not CommandRecord record)
            return;

        if (!_recordTextBoxes.TryGetValue(record, out var textBoxes))
        {
            textBoxes = new HashSet<TextBox>();

            _recordTextBoxes[record] = textBoxes;

            record.PropertyChanged += CommandRecord_PropertyChanged;
        }

        textBoxes.Add(textBox);

        var pending = FindPendingRun(record);

        if (pending != null &&
            System.Threading.Volatile.Read(ref pending.Completed) == 0)
        {
            string snapshot;

            lock (pending.OutputLock)
            {
                snapshot = pending.Output.ToString();
            }

            textBox.Text = snapshot;

            _pendingTextBoxes[pending] = textBox;
            _visibleOutputLengths[pending] = snapshot.Length;
        }
        else
        {
            textBox.Text = record.Output ?? string.Empty;
        }

        // 滚动统一交给 TextChanged 事件处理，避免重复滚动。
    }

    /// <summary>
    /// 输出框卸载时解除事件和字典引用。
    /// </summary>
    private void OutputTextBox_Unloaded(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not TextBox textBox)
            return;

        if (textBox.DataContext is not CommandRecord record)
            return;

        if (_recordTextBoxes.TryGetValue(record, out var textBoxes))
        {
            textBoxes.Remove(textBox);

            if (textBoxes.Count == 0)
            {
                record.PropertyChanged -= CommandRecord_PropertyChanged;
                _recordTextBoxes.Remove(record);
            }
        }

        var pendingItems = _pendingTextBoxes
            .Where(pair => ReferenceEquals(pair.Value, textBox))
            .Select(pair => pair.Key)
            .ToList();

        foreach (var pending in pendingItems)
        {
            _pendingTextBoxes.Remove(pending);
            _visibleOutputLengths.Remove(pending);
        }
    }

    /// <summary>
    /// 根据 CommandRecord 查找正在执行的 PendingRun。
    /// </summary>
    private PendingRun? FindPendingRun(CommandRecord record)
    {
        foreach (var runtime in _runtimes.Values)
        {
            if (runtime.Pending is { } pending &&
                ReferenceEquals(pending.Record, record))
            {
                return pending;
            }
        }

        foreach (var runtime in _adminRuntimes.Values)
        {
            if (runtime.Pending is { } pending &&
                ReferenceEquals(pending.Record, record))
            {
                return pending;
            }
        }

        return null;
    }

    /// <summary>
    /// 定时只获取新增的输出字符，并追加到 TextBox。
    /// 滚动由 TextChanged 统一处理，不再重复调用 ScrollToEnd。
    /// </summary>
    private void FlushPendingOutput()
    {
        var activePending = new HashSet<PendingRun>();

        foreach (var runtime in _runtimes.Values)
        {
            if (runtime.Pending is { } pending)
                activePending.Add(pending);
        }

        foreach (var runtime in _adminRuntimes.Values)
        {
            if (runtime.Pending is { } pending)
                activePending.Add(pending);
        }

        var staleItems = _visibleOutputLengths.Keys
            .Where(pending => !activePending.Contains(pending))
            .ToList();

        foreach (var pending in staleItems)
        {
            _visibleOutputLengths.Remove(pending);
            _pendingTextBoxes.Remove(pending);
        }

        foreach (var pending in activePending)
        {
            if (System.Threading.Volatile.Read(ref pending.Completed) != 0)
                continue;

            if (!_pendingTextBoxes.TryGetValue(
                    pending,
                    out var textBox))
            {
                continue;
            }

            if (!textBox.IsLoaded)
                continue;

            int displayedLength =
                _visibleOutputLengths.TryGetValue(
                    pending,
                    out int previousLength)
                    ? previousLength
                    : 0;

            string delta;
            int newLength;

            lock (pending.OutputLock)
            {
                int totalLength = pending.Output.Length;

                if (totalLength <= displayedLength)
                    continue;

                int deltaLength = Math.Min(
                    totalLength - displayedLength,
                    MaxOutputCharsPerTick);

                delta = pending.Output.ToString(
                    displayedLength,
                    deltaLength);

                newLength = displayedLength + deltaLength;
            }

            if (delta.Length == 0)
                continue;

            textBox.AppendText(delta);

            _visibleOutputLengths[pending] = newLength;

            // 不在这里再次 ScrollToEnd。
            // AppendText 触发的 TextChanged 会负责滚动。
        }
    }

    /// <summary>
    /// 命令完成后同步最终完整输出。
    /// </summary>
    private void CommandRecord_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CommandRecord.Output))
            return;

        if (sender is not CommandRecord record)
            return;

        if (!_recordTextBoxes.TryGetValue(
                record,
                out var textBoxes))
        {
            return;
        }

        string output = record.Output ?? string.Empty;

        foreach (var textBox in textBoxes.ToList())
        {
            if (!textBox.IsLoaded)
                continue;

            if (!string.Equals(
                    textBox.Text,
                    output,
                    StringComparison.Ordinal))
            {
                textBox.Text = output;
            }

            // TextChanged 已负责滚动，这里不重复滚动。
        }

        // 命令完成后不再需要增量显示映射。
        var completedItems = _pendingTextBoxes
            .Where(pair => ReferenceEquals(pair.Key.Record, record))
            .Select(pair => pair.Key)
            .ToList();

        foreach (var pending in completedItems)
        {
            _pendingTextBoxes.Remove(pending);
            _visibleOutputLengths.Remove(pending);
        }
    }

    private void OutputTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (AutoScrollOutputCheckBox?.IsChecked != true ||
            sender is not TextBox textBox)
        {
            return;
        }

        if (textBox.IsLoaded)
            textBox.ScrollToEnd();
    }

    private void ScrollOutputTextBoxToEnd(TextBox textBox)
    {
        if (textBox.IsLoaded)
            textBox.ScrollToEnd();
    }
}
