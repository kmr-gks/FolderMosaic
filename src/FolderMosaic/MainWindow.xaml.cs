using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FolderMosaic.Core;
using Microsoft.Win32;

namespace FolderMosaic;

public partial class MainWindow : Window
{
    private const int MaxRows = 1000;

    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Stopwatch _elapsed = new();
    private readonly ObservableCollection<ContentRow> _rows = [];
    private FolderScanner? _scanner;
    private CancellationTokenSource? _cancellation;
    private FolderNode? _folder;
    private FolderNode? _selected;
    private string _state = "";
    private bool _isRefreshing;

    public MainWindow()
    {
        InitializeComponent();
        Contents.ItemsSource = _rows;
        MetricBox.ItemsSource = new MetricChoice[]
        {
            new(FolderMetric.PhysicalSize, "ディスク上のサイズ"),
            new(FolderMetric.Size, "ファイルサイズ"),
            new(FolderMetric.FileCount, "ファイル数"),
        };
        MetricBox.SelectedValue = FolderMetric.PhysicalSize;
        PathBox.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (Elevation.IsElevated)
        {
            Title += " (管理者)";
            ElevateButton.Visibility = Visibility.Collapsed;
        }

        Map.TileClicked += OnTileClicked;
        _refreshTimer.Tick += (_, _) => Refresh();
    }

    private FolderMetric Metric => MetricBox.SelectedValue is FolderMetric metric ? metric : FolderMetric.PhysicalSize;

    private bool IsScanning => _refreshTimer.IsEnabled;

    public async void StartScan(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        FolderScanner scanner;
        try
        {
            scanner = FolderScanner.Start(path, cancellation.Token);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            MessageBox.Show(this, error.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _cancellation?.Cancel();
        _cancellation = cancellation;
        _scanner = scanner;
        _elapsed.Restart();
        _state = "調べています";
        _refreshTimer.Start();
        ScanButton.Content = "停止(_S)";
        PathBox.Text = scanner.Root.Name;
        Open(scanner.Root);

        string state;
        try
        {
            await scanner.Completion;
            state = "完了";
        }
        catch (OperationCanceledException)
        {
            state = "途中で停止";
        }
        catch (Exception error)
        {
            state = $"エラー: {error.Message}";
        }

        if (scanner == _scanner)
        {
            _elapsed.Stop();
            _refreshTimer.Stop();
            _state = state;
            ScanButton.Content = "調べる(_S)";
            Refresh();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Back && !PathBox.IsKeyboardFocusWithin)
        {
            GoUp();
            e.Handled = true;
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton == MouseButton.XButton1)
        {
            GoUp();
            e.Handled = true;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _cancellation?.Cancel();
        base.OnClosing(e);
    }

    /// <summary>Shows the contents of a folder.</summary>
    private void Open(FolderNode folder, FolderNode? selected = null)
    {
        _folder = folder;
        _rows.Clear(); // May report that the old selection is gone, so set the new one afterwards.
        _selected = selected;
        UpButton.IsEnabled = folder.Parent is not null;

        var trail = new List<FolderNode>();
        for (var node = folder; node is not null; node = node.Parent)
        {
            trail.Insert(0, node);
        }

        Trail.ItemsSource = trail;
        TrailScroller.UpdateLayout();
        TrailScroller.ScrollToRightEnd();
        Refresh();
        if (Contents.SelectedItem is { } row)
        {
            Contents.ScrollIntoView(row);
        }
    }

    private void GoUp()
    {
        if (_folder is { Parent: { } parent } folder)
        {
            Open(parent, folder); // Keep the folder we came from selected.
        }
    }

    private void Refresh()
    {
        if (_folder is not { } folder || _scanner is not { } scanner)
        {
            return;
        }

        RefreshRows(folder);
        Map.Show(folder, Metric, _selected);

        var total = folder.GetTotal(Metric);
        TotalText.Text = ValueFormatter.Format(total, Metric) + (Metric == FolderMetric.FileCount ? " 個" : "");
        TotalDetail.Text = $"ファイル {folder.TotalFileCount:N0}\nフォルダ {folder.TotalFolderCount:N0}";
        Message.Text = total > 0 ? "" : IsScanning ? "調べています…" : "表示する内容がありません";

        var inaccessible = scanner.Root.TotalInaccessibleCount;
        ProgressText.Text = $"{_state}　{scanner.ProcessedCount:N0} フォルダ"
            + (IsScanning ? $"　残り {scanner.PendingCount:N0}" : "")
            + (inaccessible > 0 ? $"　⚠ 読み取れないフォルダ {inaccessible:N0}" : "")
            + $"　{_elapsed.Elapsed.TotalSeconds:N1} 秒";
    }

    /// <summary>Updates rows in place, so that selection and scrolling survive a refresh.</summary>
    private void RefreshRows(FolderNode folder)
    {
        var total = folder.GetTotal(Metric);
        var existing = _rows.ToDictionary(row => (row.Folder, row.IsFiles));
        var wanted = folder.Children.Select(child => (Folder: child, IsFiles: false)).Append((Folder: folder, IsFiles: true));
        var rows = new List<ContentRow>();
        foreach (var key in wanted)
        {
            var row = existing.GetValueOrDefault(key) ?? new ContentRow(key.Folder, key.IsFiles);
            row.Update(Metric, total);
            if (row.Value > 0 || row.HasWarning)
            {
                rows.Add(row);
            }
        }

        rows.Sort(static (a, b) =>
        {
            var byValue = b.Value.CompareTo(a.Value);
            return byValue != 0 ? byValue : string.CompareOrdinal(a.Name, b.Name);
        });
        if (rows.Count > MaxRows)
        {
            rows.RemoveRange(MaxRows, rows.Count - MaxRows);
        }

        _isRefreshing = true;
        var kept = rows.ToHashSet();
        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            if (!kept.Contains(_rows[i]))
            {
                _rows.RemoveAt(i);
            }
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var current = _rows.IndexOf(rows[i]);
            if (current < 0)
            {
                _rows.Insert(i, rows[i]);
            }
            else if (current != i)
            {
                _rows.Move(current, i);
            }
        }

        Contents.SelectedItem = FindSelectedRow();
        _isRefreshing = false;
    }

    /// <summary>The list shows only direct subfolders, so look for the one that leads to the selection.</summary>
    private ContentRow? FindSelectedRow()
    {
        for (var node = _selected; node is not null; node = node.Parent)
        {
            if (node.Parent == _folder)
            {
                return _rows.FirstOrDefault(row => !row.IsFiles && row.Folder == node);
            }
        }

        return null;
    }

    private void Select(FolderNode? folder)
    {
        _selected = folder;
        if (_folder is not null)
        {
            Map.Show(_folder, Metric, _selected);
        }
    }

    private void OnTileClicked(Tile tile, bool isDoubleClick)
    {
        // Files and grouped folders have no view of their own; they stand for the folder around them.
        if (isDoubleClick)
        {
            if (tile.Folder != _folder)
            {
                Open(tile.Folder);
            }

            return;
        }

        Select(tile.Folder == _folder ? null : tile.Folder);
        _isRefreshing = true;
        Contents.SelectedItem = FindSelectedRow();
        _isRefreshing = false;
        if (Contents.SelectedItem is { } row)
        {
            Contents.ScrollIntoView(row);
        }
    }

    private void OnRowSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_isRefreshing)
        {
            Select(Contents.SelectedItem is ContentRow { IsFiles: false } row ? row.Folder : null);
        }
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left
            && ItemsControl.ContainerFromElement(Contents, (DependencyObject)e.OriginalSource) is not null)
        {
            OpenSelectedRow();
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OpenSelectedRow();
            e.Handled = true;
        }
    }

    private void OpenSelectedRow()
    {
        if (Contents.SelectedItem is ContentRow { IsFiles: false } row)
        {
            Open(row.Folder);
        }
    }

    private void OnTrailClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is FolderNode folder)
        {
            Open(folder);
        }
    }

    private void OnUpClick(object sender, RoutedEventArgs e) => GoUp();

    private void OnMenuOpened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        foreach (MenuItem item in menu.Items)
        {
            item.IsEnabled = _folder is not null;
        }

        ((MenuItem)menu.Items[0]).IsEnabled = _selected is not null;
    }

    private void OnViewClick(object sender, RoutedEventArgs e)
    {
        if (_selected is not null)
        {
            Open(_selected);
        }
    }

    private void OnExploreClick(object sender, RoutedEventArgs e)
    {
        if ((_selected ?? _folder)?.FullPath is not { } path)
        {
            return;
        }

        if (Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path } })?.Dispose();
        }
        else
        {
            MessageBox.Show(this, $"フォルダが見つかりません: {path}", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        if ((_selected ?? _folder)?.FullPath is not { } path)
        {
            return;
        }

        try
        {
            Clipboard.SetText(path);
        }
        catch (ExternalException)
        {
            MessageBox.Show(
                this, "クリップボードを他のアプリが使用中です。もう一度試してください。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnScanClick(object sender, RoutedEventArgs e)
    {
        if (IsScanning)
        {
            _cancellation?.Cancel();
        }
        else
        {
            StartScan(PathBox.Text);
        }
    }

    private void OnPathKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            StartScan(PathBox.Text);
            e.Handled = true;
        }
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "調べるフォルダを選択" };
        if (Directory.Exists(PathBox.Text))
        {
            dialog.InitialDirectory = PathBox.Text;
        }

        if (dialog.ShowDialog(this) == true)
        {
            StartScan(dialog.FolderName);
        }
    }

    private void OnElevateClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Elevation.TryStartElevated(_scanner?.Root.FullPath))
            {
                Close();
            }
        }
        catch (Win32Exception error)
        {
            MessageBox.Show(this, error.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnMetricChanged(object sender, SelectionChangedEventArgs e) => Refresh();

    private sealed record MetricChoice(FolderMetric Metric, string Label);
}
