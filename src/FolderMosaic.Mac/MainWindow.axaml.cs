using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FolderMosaic.Core;

namespace FolderMosaic;

public partial class MainWindow : Window
{
    private const int MaxRows = 1000;

    // In the order of the items in MetricBox.
    private static readonly FolderMetric[] Metrics =
        [FolderMetric.PhysicalSize, FolderMetric.Size, FolderMetric.FileCount];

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
        MetricBox.SelectedIndex = 0;
        Contents.ContextMenu = CreateMenu();
        Map.ContextMenu = CreateMenu();
        PathBox.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (Elevation.IsElevated)
        {
            Title += " (管理者)";
            ElevateButton.IsVisible = false;
        }

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Map.TileClicked += OnTileClicked;
        _refreshTimer.Tick += (_, _) => Refresh();
    }

    private FolderMetric Metric => Metrics[Math.Max(0, MetricBox.SelectedIndex)];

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
            await MessageWindow.ShowAsync(this, error.Message);
            return;
        }

        _cancellation?.Cancel();
        _cancellation = cancellation;
        _scanner = scanner;
        _elapsed.Restart();
        _state = "調べています";
        _refreshTimer.Start();
        ScanButton.Content = "停止";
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
            ScanButton.Content = "調べる";
            Refresh();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.XButton1Pressed)
        {
            GoUp();
            e.Handled = true;
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        _cancellation?.Cancel();
        base.OnClosing(e);
    }

    /// <summary>Handles keys before the focused control does.</summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Back && !PathBox.IsKeyboardFocusWithin)
        {
            GoUp();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Contents.IsKeyboardFocusWithin)
        {
            OpenSelectedRow();
            e.Handled = true;
        }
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
        TrailScroller.Offset = new Vector(TrailScroller.Extent.Width, 0);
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

    private void OnRowSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isRefreshing)
        {
            Select(Contents.SelectedItem is ContentRow { IsFiles: false } row ? row.Folder : null);
        }
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null)
        {
            OpenSelectedRow();
        }
    }

    private void OpenSelectedRow()
    {
        if (Contents.SelectedItem is ContentRow { IsFiles: false } row)
        {
            Open(row.Folder);
        }
    }

    private void OnTrailClick(object? sender, RoutedEventArgs e)
    {
        if (((Control)sender!).DataContext is FolderNode folder)
        {
            Open(folder);
        }
    }

    private void OnUpClick(object? sender, RoutedEventArgs e) => GoUp();

    private ContextMenu CreateMenu()
    {
        var view = new MenuItem { Header = "中を見る" };
        view.Click += OnViewClick;
        var reveal = new MenuItem { Header = "Finderで開く" };
        reveal.Click += OnRevealClick;
        var copy = new MenuItem { Header = "パスをコピー" };
        copy.Click += OnCopyPathClick;

        var menu = new ContextMenu { ItemsSource = new[] { view, reveal, copy } };
        menu.Opening += (_, _) =>
        {
            view.IsEnabled = _selected is not null;
            reveal.IsEnabled = copy.IsEnabled = _folder is not null;
        };
        return menu;
    }

    private void OnViewClick(object? sender, RoutedEventArgs e)
    {
        if (_selected is not null)
        {
            Open(_selected);
        }
    }

    private async void OnRevealClick(object? sender, RoutedEventArgs e)
    {
        if ((_selected ?? _folder)?.FullPath is not { } path)
        {
            return;
        }

        if (!Directory.Exists(path))
        {
            await MessageWindow.ShowAsync(this, $"フォルダが見つかりません: {path}");
            return;
        }

        // An app or another bundle would be started, so show it in its folder instead.
        var isBundle = Path.HasExtension(path);
        var start = new ProcessStartInfo("/usr/bin/open");
        if (isBundle)
        {
            start.ArgumentList.Add("-R");
        }

        start.ArgumentList.Add(path);
        Process.Start(start)?.Dispose();
    }

    private async void OnCopyPathClick(object? sender, RoutedEventArgs e)
    {
        if ((_selected ?? _folder)?.FullPath is { } path && Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(path);
        }
    }

    private void OnScanClick(object? sender, RoutedEventArgs e)
    {
        if (IsScanning)
        {
            _cancellation?.Cancel();
        }
        else
        {
            StartScan(PathBox.Text ?? "");
        }
    }

    private void OnPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            StartScan(PathBox.Text ?? "");
            e.Handled = true;
        }
    }

    private async void OnBrowseClick(object? sender, RoutedEventArgs e)
    {
        var options = new FolderPickerOpenOptions { Title = "調べるフォルダを選択" };
        if (Directory.Exists(PathBox.Text))
        {
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(PathBox.Text);
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(options);
        if (folders is [var folder, ..] && folder.TryGetLocalPath() is { } path)
        {
            StartScan(path);
        }
    }

    private async void OnElevateClick(object? sender, RoutedEventArgs e)
    {
        ElevateButton.IsEnabled = false; // The password prompt is not modal to this window.
        try
        {
            if (await Elevation.TryStartElevatedAsync(_scanner?.Root.FullPath))
            {
                Close();
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            await MessageWindow.ShowAsync(this, error.Message);
        }
        finally
        {
            ElevateButton.IsEnabled = true;
        }
    }

    private void OnMetricChanged(object? sender, SelectionChangedEventArgs e) => Refresh();

}
