
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace CMDEnhancedManager;

public partial class MainWindow : Window
{
    private int _lastRecordsSignature;
    private bool _recordsSignatureInitialized;
    private bool _scrollUpdatePending;
    private bool _recordsCollapsed;
    private GridLength _expandedRecordsHeight = new GridLength(260);

    private void RecordsCollapseToggle_Click(object sender, RoutedEventArgs e)
    {
        if (MainContentGrid == null ||
            RecordsScrollViewer == null ||
            RecordsPanelBorder == null)
            return;

        var rows = MainContentGrid.RowDefinitions;

        if (!_recordsCollapsed)
        {
            // 保存用户当前设置的结果区域高度。
            _expandedRecordsHeight = rows[1].Height;

            _recordsCollapsed = true;

            RecordsScrollViewer.Visibility = Visibility.Collapsed;

            // 只缩小结果面板本身，不压缩底部命令输入区域。
            RecordsPanelBorder.Height = 66;
            RecordsPanelBorder.VerticalAlignment = VerticalAlignment.Top;

            // 保持结果区域所在行弹性布局，
            // 让底部命令输入区域继续固定在窗口底部。
            rows[1].Height = new GridLength(1, GridUnitType.Star);
            rows[1].MinHeight = 66;

            // 隐藏中间分隔条。
            rows[2].Height = new GridLength(0);
            rows[2].MinHeight = 0;

            if (sender is System.Windows.Controls.Primitives.ToggleButton toggle)
                toggle.Content = "展开结果";
        }
        else
        {
            _recordsCollapsed = false;

            // 恢复结果面板原来的拉伸方式。
            RecordsPanelBorder.ClearValue(FrameworkElement.HeightProperty);
            RecordsPanelBorder.VerticalAlignment = VerticalAlignment.Stretch;

            // 恢复折叠前用户设置的高度。
            rows[1].Height = _expandedRecordsHeight;
            rows[1].MinHeight = 66;

            // 恢复分隔条。
            rows[2].Height = new GridLength(6);
            rows[2].MinHeight = 6;

            RecordsScrollViewer.Visibility = Visibility.Visible;

            if (sender is System.Windows.Controls.Primitives.ToggleButton toggle)
                toggle.Content = "折叠结果";
        }
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // WPF 的首次 SizeChanged 可能早于 HWND 完成创建；
        // 在 Loaded 后再应用一次真正的顶层窗口区域。
        Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(ApplyWindowRegion)
        );

        RecordsItems.LayoutUpdated -= RecordsItems_LayoutUpdated;
        RecordsItems.LayoutUpdated += RecordsItems_LayoutUpdated;
        _recordsSignatureInitialized = false;
        CheckRecordsAndScroll();
    }

    private void RecordsItems_LayoutUpdated(object? sender, EventArgs e)
    {
        CheckRecordsAndScroll();
    }

    private void CheckRecordsAndScroll()
    {
        if (!IsLoaded || RecordsItems == null || RecordsScrollViewer == null)
            return;

        var records = RecordsItems.ItemsSource as IEnumerable<CommandRecord>;
        if (records == null)
            return;

        var list = records.ToList();
        var hash = new HashCode();
        hash.Add(list.Count);

        foreach (var record in list)
        {
            hash.Add(record.Command);
            // 输出文本由独立输出框处理，不参与布局哈希。
            hash.Add(record.Status);
            hash.Add(record.Duration);
            hash.Add(record.IsExpanded);
        }

        int currentSignature = hash.ToHashCode();

        if (_selectedTask != null && FoldAllRecordsButton != null)
        {
            FoldAllRecordsButton.IsEnabled = list.Count > 0;
            FoldAllRecordsButton.Content =
                list.Any(record => !record.IsExpanded)
                    ? "全部展开"
                    : "全部折叠";
        }

        if (_recordsSignatureInitialized &&
            currentSignature == _lastRecordsSignature)
            return;

        _lastRecordsSignature = currentSignature;
        _recordsSignatureInitialized = true;

        if (AutoScrollRecordsCheckBox?.IsChecked != true ||
            _scrollUpdatePending)
            return;

        _scrollUpdatePending = true;

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _scrollUpdatePending = false;

            if (!IsLoaded || RecordsScrollViewer == null)
                return;

            RecordsScrollViewer.UpdateLayout();
            RecordsScrollViewer.ScrollToEnd();
        }));
    }

    private void ScrollRecordsToEnd_Click(object sender, RoutedEventArgs e)
    {
        RecordsScrollViewer?.UpdateLayout();
        RecordsScrollViewer?.ScrollToEnd();
    }

    private void ScrollOutputToEnd_Click(object sender, RoutedEventArgs e)
    {
        if (RecordsItems == null)
            return;

        var boxes = FindVisualChildren<TextBox>(RecordsItems).ToList();

        if (boxes.Count > 0)
            boxes[^1].ScrollToEnd();
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent)
        where T : DependencyObject
    {
        if (parent == null)
            yield break;

        int count = VisualTreeHelper.GetChildrenCount(parent);

        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is T target)
                yield return target;

            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }
}
