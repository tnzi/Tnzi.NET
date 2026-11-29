namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// Adam7 隔行的七遍（PNG 规范第 8.2 节）：每一遍取哪些行、哪些列。
/// </summary>
/// <remarks>
/// 不隔行的图看成只有一遍、起点 (0, 0)、步长 1。某一遍宽或高为 0 时（小图上常见）这一遍整个不存在，
/// 连滤波类型字节都没有（第 8.2 节末段）。
/// </remarks>
internal static class PngInterlace
{
    /// <summary>Adam7 的遍数。</summary>
    public const int Adam7Passes = 7;

    private static ReadOnlySpan<byte> ColumnStart => [0, 4, 0, 2, 0, 1, 0];

    private static ReadOnlySpan<byte> RowStart => [0, 0, 4, 0, 2, 0, 1];

    private static ReadOnlySpan<byte> ColumnStep => [8, 8, 4, 4, 2, 2, 1];

    private static ReadOnlySpan<byte> RowStep => [8, 8, 8, 4, 4, 2, 2];

    /// <summary>
    /// 一遍的几何：起点、步长与这一遍的宽高。
    /// </summary>
    /// <param name="pass">0 起的遍号；<paramref name="interlaced"/> 为 false 时只有第 0 遍。</param>
    /// <param name="interlaced">是否 Adam7。</param>
    /// <param name="width">整图宽度。</param>
    /// <param name="height">整图高度。</param>
    public static (int X0, int Y0, int Dx, int Dy, int Width, int Height) Pass(int pass, bool interlaced, int width, int height)
    {
        if (!interlaced)
        {
            return (0, 0, 1, 1, width, height);
        }

        int x0 = ColumnStart[pass], y0 = RowStart[pass], dx = ColumnStep[pass], dy = RowStep[pass];
        var passWidth = width > x0 ? (int)(((long)width - x0 + dx - 1) / dx) : 0;
        var passHeight = height > y0 ? (int)(((long)height - y0 + dy - 1) / dy) : 0;
        return (x0, y0, dx, dy, passWidth, passHeight);
    }
}
