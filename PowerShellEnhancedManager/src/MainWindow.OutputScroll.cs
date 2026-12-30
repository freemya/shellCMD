
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace PowerShellEnhancedManager;

public partial class MainWindow : Window
{
    private readonly ConditionalWeakTable<CommandRecord, OutputTextBoxReference>
        _outputTextBoxCache = new();

    private readonly HashSet<TextBox> _pendingOutputScrollBoxes = new();

    private bool _outputScrollPending;

    private sealed class OutputTextBoxReference
    {
        public WeakReference<TextBox> TextBox { get; }

        public OutputTextBoxReference(TextBox textBox)
        {
            TextBox = new WeakReference<TextBox>(textBox);
        }
    }

    // 优先从缓存查找；缓存失效时才扫描视觉树。
    private TextBox? FindOutputTextBox(CommandRecord record)
    {
        if (_outputTextBoxCache.TryGetValue(record, out var cached) &&
            cached.TextBox.TryGetTarget(out var cachedBox) &&
            cachedBox.IsLoaded &&
            ReferenceEquals(cachedBox.DataContext, record))
        {
            return cachedBox;
        }

        _outputTextBoxCache.Remove(record);

        if (RecordsItems == null)
            return null;

        foreach (var box in FindVisualChildren<TextBox>(RecordsItems))
        {
            if (!box.IsLoaded ||
                !ReferenceEquals(box.DataContext, record))
            {
                continue;
            }

            _outputTextBoxCache.Remove(record);
            _outputTextBoxCache.Add(
                record,
                new OutputTextBoxReference(box)
            );

            return box;
        }

        return null;
    }

    // 只在 UI 线程调用。直接追加新文本，不替换整个 TextBox.Text。
    private void AppendOutputChunk(CommandRecord record, string chunk)
    {
        if (string.IsNullOrEmpty(chunk) ||
            RecordsItems == null ||
            !IsLoaded)
        {
            return;
        }

        var textBox = FindOutputTextBox(record);

        if (textBox == null)
            return;

        // 第一次实时追加时解除完整字符串绑定。
        // 完整输出仍由 CommandRecord.Output 保存。
        if (BindingOperations.IsDataBound(textBox, TextBox.TextProperty))
        {
            BindingOperations.ClearBinding(
                textBox,
                TextBox.TextProperty
            );
        }

        textBox.AppendText(chunk);

        if (AutoScrollOutputCheckBox?.IsChecked == true)
            QueueOutputScroll(textBox);

        CheckRecordsAndScroll();
    }

    private void QueueOutputScroll(TextBox textBox)
    {
        if (!textBox.IsLoaded)
            return;

        _pendingOutputScrollBoxes.Add(textBox);

        if (_outputScrollPending)
            return;

        _outputScrollPending = true;

        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() =>
            {
                _outputScrollPending = false;

                if (!IsLoaded)
                {
                    _pendingOutputScrollBoxes.Clear();
                    return;
                }

                var boxes = new List<TextBox>(
                    _pendingOutputScrollBoxes
                );

                _pendingOutputScrollBoxes.Clear();

                foreach (var box in boxes)
                {
                    if (!box.IsLoaded)
                        continue;

                    box.ScrollToEnd();
                }
            })
        );
    }

    private void OutputTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (sender is not TextBox textBox)
            return;

        if (AutoScrollOutputCheckBox?.IsChecked != true)
            return;

        QueueOutputScroll(textBox);
    }
}
