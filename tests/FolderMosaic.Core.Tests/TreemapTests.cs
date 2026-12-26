namespace FolderMosaic.Core.Tests;

public sealed class TreemapTests
{
    private const double Width = 800;
    private const double Height = 500;

    [Fact]
    public void SquarifyDividesTheAreaInProportion()
    {
        double[] values = [60, 60, 40, 30, 20, 20, 10];

        var bounds = Treemap.Squarify(values, new TileBounds(5, 7, 600, 400));

        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(values[i] * 1000, bounds[i].Width * bounds[i].Height, 3);
            Assert.InRange(bounds[i].X, 5 - 1e-6, 605);
            Assert.InRange(bounds[i].Right, 5, 605 + 1e-6);
            Assert.InRange(bounds[i].Y, 7 - 1e-6, 407);
            Assert.InRange(bounds[i].Bottom, 7, 407 + 1e-6);
            Assert.InRange(Math.Max(bounds[i].Width / bounds[i].Height, bounds[i].Height / bounds[i].Width), 1, 3);
        }

        AssertNoOverlap(bounds);
    }

    [Fact]
    public void ShowsFoldersAndDirectFilesLargestFirst()
    {
        var root = CreateFolder("root", null, 300, ("small", 100), ("big", 600));

        var tiles = Compute(root);

        Assert.Equal(
            [(TileKind.Folder, "big", 600L), (TileKind.Files, "root", 300L), (TileKind.Folder, "small", 100L)],
            tiles.Select(tile => (tile.Kind, tile.Folder.Name, tile.Value)));
        AssertNoOverlap([.. tiles.Select(tile => tile.Bounds)]);
    }

    [Fact]
    public void GroupsFoldersTooSmallToSee()
    {
        var root = CreateFolder(
            "root", null, 0, [("big", 1_000_000), .. Enumerable.Range(0, 50).Select(i => ($"s{i}", 100L))]);

        var tiles = Compute(root);

        var others = Assert.Single(tiles, tile => tile.Kind == TileKind.Others);
        Assert.Equal(50, others.Count);
        Assert.Equal(5000, others.Value);
        Assert.Same(root, others.Folder);
    }

    [Fact]
    public void DrawsContentsInsideTheirFolder()
    {
        var root = new FolderNode("root", null);
        var outer = new FolderNode("outer", root);
        root.SetContents(new FolderContents([outer], 0, 0, 0, null, false));
        FillFolder(outer, 0, ("a", 500), ("b", 500));

        var tiles = Compute(root);

        Assert.Equal(["outer", "a", "b"], tiles.Select(tile => tile.Folder.Name));
        Assert.Equal([0, 1, 1], tiles.Select(tile => tile.Level));
        Assert.True(tiles[0].IsOpen);
        Assert.All(tiles.Skip(1), tile =>
        {
            Assert.True(tile.Bounds.X >= tiles[0].Bounds.X && tile.Bounds.Right <= tiles[0].Bounds.Right);
            Assert.True(tile.Bounds.Y >= tiles[0].Bounds.Y + Treemap.HeaderHeight);
            Assert.True(tile.Bounds.Bottom <= tiles[0].Bounds.Bottom);
        });
    }

    [Fact]
    public void HitTestFindsTheInnermostTile()
    {
        var root = new FolderNode("root", null);
        var outer = new FolderNode("outer", root);
        root.SetContents(new FolderContents([outer], 0, 0, 0, null, false));
        FillFolder(outer, 0, ("inner", 500));
        var tiles = Compute(root);

        Assert.Equal("inner", Treemap.HitTest(tiles, Width / 2, Height / 2)?.Folder.Name);
        Assert.Equal("outer", Treemap.HitTest(tiles, Width / 2, 8)?.Folder.Name);
        Assert.Null(Treemap.HitTest(tiles, Width + 1, 8));
    }

    [Fact]
    public void ReturnsNothingWithoutContentOrSpace()
    {
        Assert.Empty(Compute(new FolderNode("empty", null)));
        Assert.Empty(Treemap.Compute(CreateFolder("root", null, 5), FolderMetric.Size, 0, 100));
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1,023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048575, "1.0 MB")]
    [InlineData(5368709120, "5.0 GB")]
    public void FormatsSizesLikeExplorer(long bytes, string expected) =>
        Assert.Equal(expected, ValueFormatter.FormatSize(bytes));

    private static List<Tile> Compute(FolderNode folder) =>
        Treemap.Compute(folder, FolderMetric.Size, Width, Height);

    private static FolderNode CreateFolder(
        string name, FolderNode? parent, long ownSize, params (string Name, long Size)[] children)
    {
        var folder = new FolderNode(name, parent);
        FillFolder(folder, ownSize, children);
        return folder;
    }

    private static void FillFolder(FolderNode folder, long ownSize, params (string Name, long Size)[] children)
    {
        var nodes = children.Select(child => new FolderNode(child.Name, folder)).ToArray();
        folder.SetContents(new FolderContents(nodes, ownSize, ownSize, 1, null, false));
        foreach (var (node, child) in nodes.Zip(children))
        {
            node.SetContents(new FolderContents([], child.Size, child.Size, 1, null, false));
        }
    }

    private static void AssertNoOverlap(TileBounds[] bounds)
    {
        for (var i = 0; i < bounds.Length; i++)
        {
            for (var j = i + 1; j < bounds.Length; j++)
            {
                var width = Math.Min(bounds[i].Right, bounds[j].Right) - Math.Max(bounds[i].X, bounds[j].X);
                var height = Math.Min(bounds[i].Bottom, bounds[j].Bottom) - Math.Max(bounds[i].Y, bounds[j].Y);
                Assert.True(width < 1e-6 || height < 1e-6, $"{i} and {j} overlap");
            }
        }
    }
}
