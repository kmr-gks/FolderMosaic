namespace FolderMosaic.Core;

public readonly record struct TileBounds(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool Contains(double x, double y) => x >= X && x < Right && y >= Y && y < Bottom;

    public TileBounds Shrink(double left, double top, double right, double bottom) => new(
        X + left,
        Y + top,
        Math.Max(0, Width - left - right),
        Math.Max(0, Height - top - bottom));
}

public enum TileKind
{
    /// <summary>A subfolder with everything in it.</summary>
    Folder,

    /// <summary>The files directly in <see cref="Tile.Folder"/>.</summary>
    Files,

    /// <summary>Several subfolders of <see cref="Tile.Folder"/>, each too small to see.</summary>
    Others,
}

/// <param name="Folder">The folder shown, or for other kinds the folder that contains the items.</param>
/// <param name="Count">Number of folders in an <see cref="TileKind.Others"/> tile; otherwise 0.</param>
/// <param name="Level">Nesting depth, 0 for the direct contents of the folder being viewed.</param>
/// <param name="IsOpen">Whether the contents are drawn inside, below a header.</param>
public readonly record struct Tile(
    TileKind Kind, FolderNode Folder, long Value, int Count, int Level, TileBounds Bounds, bool IsOpen);

/// <summary>
/// Lays out a folder as a nested treemap: every rectangle's area stands for its share of the folder
/// around it. Uses the squarified method of Bruls, Huizing and van Wijk (2000), which keeps
/// rectangles close to squares so that their areas are easy to compare.
/// </summary>
public static class Treemap
{
    public const double HeaderHeight = 22;
    public const int MaxLevels = 5;

    private const double Gap = 2;
    private const double Padding = 3;
    private const double MinArea = 60;
    private const double MinOpenWidth = 90;
    private const double MinOpenHeight = 70;

    /// <summary>Lays out the contents of a folder. Outer tiles come before the tiles inside them.</summary>
    public static List<Tile> Compute(FolderNode folder, FolderMetric metric, double width, double height)
    {
        var tiles = new List<Tile>();
        AddContents(tiles, folder, metric, new TileBounds(0, 0, width, height), 0);
        return tiles;
    }

    /// <summary>Finds the innermost tile at a point.</summary>
    public static Tile? HitTest(IReadOnlyList<Tile> tiles, double x, double y)
    {
        for (var i = tiles.Count - 1; i >= 0; i--)
        {
            if (tiles[i].Bounds.Contains(x, y))
            {
                return tiles[i];
            }
        }

        return null;
    }

    private static void AddContents(
        List<Tile> tiles, FolderNode folder, FolderMetric metric, TileBounds area, int level)
    {
        var items = GetItems(folder, metric, area.Width * area.Height);
        var bounds = Squarify([.. items.Select(item => (double)item.Value)], area);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var tile = bounds[i].Shrink(Gap / 2, Gap / 2, Gap / 2, Gap / 2);
            if (tile.Width <= 0 || tile.Height <= 0)
            {
                continue;
            }

            var isOpen = item.Kind == TileKind.Folder
                && level + 1 < MaxLevels
                && tile.Width >= MinOpenWidth
                && tile.Height >= MinOpenHeight
                && item.Folder.Children.Count > 0;

            tiles.Add(new Tile(item.Kind, item.Folder, item.Value, item.Count, level, tile, isOpen));
            if (isOpen)
            {
                AddContents(
                    tiles, item.Folder, metric, tile.Shrink(Padding, HeaderHeight, Padding, Padding), level + 1);
            }
        }
    }

    /// <summary>Lists what to draw for a folder, largest first.</summary>
    private static List<Item> GetItems(FolderNode folder, FolderMetric metric, double area)
    {
        var children = folder.Children;
        var values = new long[children.Count];
        var own = folder.GetOwn(metric);
        var total = own;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = children[i].GetTotal(metric);
            total += values[i];
        }

        var items = new List<Item>();
        if (total <= 0 || area <= 0)
        {
            return items;
        }

        var smallest = MinArea / area * total;
        long othersValue = 0;
        var othersCount = 0;
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] >= smallest)
            {
                items.Add(new Item(TileKind.Folder, children[i], values[i], 0));
            }
            else if (values[i] > 0)
            {
                othersValue += values[i];
                othersCount++;
            }
        }

        if (own > 0)
        {
            items.Add(new Item(TileKind.Files, folder, own, 0));
        }

        if (othersCount > 0)
        {
            items.Add(new Item(TileKind.Others, folder, othersValue, othersCount));
        }

        // The name decides ties, so equal items don't swap places while a scan refreshes the view.
        items.Sort(static (a, b) =>
        {
            var byValue = b.Value.CompareTo(a.Value);
            return byValue != 0 ? byValue : string.CompareOrdinal(a.Folder.Name, b.Folder.Name);
        });
        return items;
    }

    /// <summary>Divides an area in proportion to the values, which must be positive and descending.</summary>
    internal static TileBounds[] Squarify(double[] values, TileBounds area)
    {
        var result = new TileBounds[values.Length];
        var remaining = area;
        var remainingValue = values.Sum();
        var start = 0;

        while (start < values.Length)
        {
            if (remaining.Width <= 0 || remaining.Height <= 0 || remainingValue <= 0)
            {
                break; // Rounding used up the space; what is left keeps an empty size.
            }

            // Fill a strip along the shorter side, for as long as that makes its tiles squarer.
            var side = Math.Min(remaining.Width, remaining.Height);
            var pixelsPerUnit = remaining.Width * remaining.Height / remainingValue;
            var end = start + 1;
            var stripValue = values[start];
            var worst = GetWorstRatio(values[start], values[start], stripValue, side, pixelsPerUnit);
            while (end < values.Length)
            {
                var candidate = stripValue + values[end];
                var ratio = GetWorstRatio(values[start], values[end], candidate, side, pixelsPerUnit);
                if (ratio > worst)
                {
                    break;
                }

                worst = ratio;
                stripValue = candidate;
                end++;
            }

            var isVertical = remaining.Width >= remaining.Height;
            var thickness = end == values.Length
                ? Math.Max(remaining.Width, remaining.Height)
                : stripValue * pixelsPerUnit / side;
            var offset = 0.0;
            for (var i = start; i < end; i++)
            {
                var length = values[i] / stripValue * side;
                result[i] = isVertical
                    ? new TileBounds(remaining.X, remaining.Y + offset, thickness, length)
                    : new TileBounds(remaining.X + offset, remaining.Y, length, thickness);
                offset += length;
            }

            remaining = isVertical
                ? remaining.Shrink(thickness, 0, 0, 0)
                : remaining.Shrink(0, thickness, 0, 0);
            remainingValue -= stripValue;
            start = end;
        }

        return result;
    }

    /// <summary>The most stretched width-to-height ratio in a strip; 1 would be all squares.</summary>
    private static double GetWorstRatio(
        double largest, double smallest, double stripValue, double side, double pixelsPerUnit)
    {
        var stripArea = stripValue * pixelsPerUnit;
        var scale = side * side / (stripArea * stripArea);
        return Math.Max(scale * largest * pixelsPerUnit, 1 / (scale * smallest * pixelsPerUnit));
    }

    private readonly record struct Item(TileKind Kind, FolderNode Folder, long Value, int Count);
}
