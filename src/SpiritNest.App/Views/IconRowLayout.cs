namespace SpiritNest.Views;

/// <summary>
/// Island rows: row count is ceil(count / max), then counts differ by at most one.
/// Earlier rows take the extra icon. Nest does not use this; it wraps at max.
/// </summary>
public static class IconRowLayout
{
    public static int[] Split(int count, int maxPerRow)
    {
        if (count <= 0) return [];
        maxPerRow = Math.Max(1, maxPerRow);
        var rows = (int)Math.Ceiling(count / (double)maxPerRow);
        var baseCount = count / rows;
        var extra = count % rows;
        var result = new int[rows];
        for (var i = 0; i < rows; i++)
            result[i] = baseCount + (i < extra ? 1 : 0);
        return result;
    }
}
