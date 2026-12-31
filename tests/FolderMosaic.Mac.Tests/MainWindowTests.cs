using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FolderMosaic.Core;
using FolderMosaic.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace FolderMosaic.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class MainWindowTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("FolderMosaicUi").FullName;

    public MainWindowTests()
    {
        Write("写真/2024/a.jpg", 600_000);
        Write("写真/2025/b.jpg", 300_000);
        Write("書類/report.pdf", 200_000);
        Write("書類/下書き/note.txt", 50_000);
        Write("音楽/song.mp3", 120_000);
        Write("memo.txt", 90_000);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [AvaloniaFact]
    public async Task ListsContentsBySize()
    {
        var window = await OpenAsync();

        Assert.Equal(["写真", "書類", "音楽", "ファイル 1個"], GetRows(window).Select(row => row.Name));
        Assert.StartsWith("完了", Get<TextBlock>(window, "ProgressText").Text);
        Assert.Equal("ファイル 6\nフォルダ 6", Get<TextBlock>(window, "TotalDetail").Text);
        Save(window, "light");
    }

    [AvaloniaFact]
    public async Task OpensAndLeavesFoldersFromTheMap()
    {
        var window = await OpenAsync();
        var target = GetPointInMap(window, "写真");

        Click(window, target, MouseButton.Left);
        Assert.Equal("写真", (Get<ListBox>(window, "Contents").SelectedItem as ContentRow)?.Name);
        Save(window, "selected");

        window.MouseDown(target, MouseButton.Left);
        window.MouseUp(target, MouseButton.Left);
        Assert.Equal(["2024", "2025"], GetRows(window).Select(row => row.Name));

        Get<ListBox>(window, "Contents").SelectedIndex = 1;
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        Assert.Equal(4, GetRows(window).Length);
        Assert.Equal("写真", (Get<ListBox>(window, "Contents").SelectedItem as ContentRow)?.Name);
    }

    [AvaloniaFact]
    public async Task OpensTheSelectedRowWithEnter()
    {
        var window = await OpenAsync();
        var list = Get<ListBox>(window, "Contents");
        list.SelectedIndex = 1;
        list.ContainerFromIndex(1)!.Focus();

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        Assert.Equal(["ファイル 1個", "下書き"], GetRows(window).Select(row => row.Name));
    }

    [AvaloniaFact]
    public async Task OpensARowWithADoubleClick()
    {
        var window = await OpenAsync();
        var row = Get<ListBox>(window, "Contents").ContainerFromIndex(1)!;
        var point = row.TranslatePoint(new Point(60, 12), window)!.Value;

        Click(window, point, MouseButton.Left);
        Click(window, point, MouseButton.Left);

        Assert.Equal(["ファイル 1個", "下書き"], GetRows(window).Select(item => item.Name));
    }

    [AvaloniaFact]
    public async Task GoesBackThroughTheTrail()
    {
        var window = await OpenAsync();
        Click(window, GetPointInMap(window, "写真"), MouseButton.Left);
        Click(window, GetPointInMap(window, "写真"), MouseButton.Left);
        window.UpdateLayout();

        var trail = Get<ItemsControl>(window, "Trail").GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal(2, trail.Length);
        Press(trail[0]);

        Assert.Equal(4, GetRows(window).Length);
    }

    [AvaloniaFact]
    public async Task ComparesTheChosenValue()
    {
        var window = await OpenAsync();
        var metric = Get<ComboBox>(window, "MetricBox");

        metric.SelectedIndex = 1;
        Assert.Equal("1.3 MB", Get<TextBlock>(window, "TotalText").Text);

        metric.SelectedIndex = 2;
        Assert.Equal("6 個", Get<TextBlock>(window, "TotalText").Text);
    }

    [AvaloniaFact]
    public async Task CopiesThePathFromTheMenu()
    {
        var window = await OpenAsync();
        Click(window, GetPointInMap(window, "写真"), MouseButton.Right);
        var menu = Get<TreemapView>(window, "Map").ContextMenu!;
        Assert.True(menu.IsOpen);
        var items = menu.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(["中を見る", "Finderで開く", "パスをコピー"], items.Select(item => item.Header));
        Assert.All(items, item => Assert.True(item.IsEnabled));

        items[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        Assert.Equal(Path.Combine(_root, "写真"), await window.Clipboard!.TryGetTextAsync());
    }

    [AvaloniaFact]
    public async Task DescribesTheTileUnderThePointer()
    {
        var window = await OpenAsync();
        var map = Get<TreemapView>(window, "Map");

        window.MouseMove(GetPointInMap(window, "写真"));

        Assert.True(ToolTip.GetIsOpen(map));
        Assert.StartsWith("写真\n", ToolTip.GetTip(map) as string);
        window.MouseMove(new Point(5, 5));
        Assert.False(ToolTip.GetIsOpen(map));
    }

    [AvaloniaFact]
    public async Task ExplainsAMissingFolder()
    {
        var window = new MainWindow();
        window.Show();

        window.StartScan(Path.Combine(_root, "missing"));
        await Task.Yield();

        var message = Assert.Single(window.OwnedWindows);
        Assert.Contains("フォルダが見つかりません", message.GetVisualDescendants().OfType<TextBlock>().First().Text);
        message.Close();
    }

    [AvaloniaFact]
    public async Task FollowsDarkMode()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        try
        {
            Save(await OpenAsync(), "dark");
        }
        finally
        {
            Application.Current.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    [Fact]
    public void QuotesPathsForTheShell() => Assert.Equal(
        @"'/Applications/A B' '/tmp/it'\''s $HOME' > /dev/null 2>&1 &",
        Elevation.CreateCommand("/Applications/A B", "/tmp/it's $HOME"));

    private static T Get<T>(Window window, string name) where T : Control => window.FindControl<T>(name)!;

    private static ContentRow[] GetRows(Window window) =>
        [.. Get<ListBox>(window, "Contents").Items.OfType<ContentRow>()];

    private static void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Click(Window window, Point point, MouseButton button)
    {
        window.MouseMove(point);
        window.MouseDown(point, button);
        window.MouseUp(point, button);
    }

    /// <summary>A point in the header of a folder directly below the one being viewed.</summary>
    private Point GetPointInMap(Window window, string name)
    {
        var map = Get<TreemapView>(window, "Map");
        var folder = GetRows(window).Single(row => row.Name == name).Folder;
        var tile = Treemap.Compute(folder.Parent!, FolderMetric.PhysicalSize, map.Bounds.Width, map.Bounds.Height)
            .Single(item => item.Kind == TileKind.Folder && item.Folder == folder);
        return map.TranslatePoint(new Point(tile.Bounds.X + 30, tile.Bounds.Y + 8), window)!.Value;
    }

    /// <summary>Keeps a picture of the window if the variable SCREENSHOT_DIR is set.</summary>
    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("SCREENSHOT_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        }
    }

    private async Task<MainWindow> OpenAsync()
    {
        var window = new MainWindow();
        window.Show();
        window.StartScan(_root);
        var progress = Get<TextBlock>(window, "ProgressText");
        for (var i = 0; i < 200 && progress.Text?.StartsWith("完了", StringComparison.Ordinal) != true; i++)
        {
            await Task.Delay(50);
        }

        window.CaptureRenderedFrame(); // Lays out the tiles, which clicks are matched against.
        return window;
    }

    private void Write(string relativePath, int length)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var data = new byte[length];
        Random.Shared.NextBytes(data);
        File.WriteAllBytes(path, data);
    }
}
