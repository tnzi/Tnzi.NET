namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 一个字形的 TrueType 轮廓（字体单位，y 向上），组合字形已经展开成各分量变换之后的点。
/// </summary>
/// <remarks>
/// 轮廓 i 由 <see cref="Points"/> 的 [上一条轮廓的终点 + 1, <see cref="ContourEnds"/>[i]] 组成；
/// 相邻两个曲线外的点之间隐含一个位于两者中点的曲线上的点（TrueType 的二次 B 样条约定）。
/// </remarks>
internal sealed class GlyphOutline
{
    private readonly GlyphPoint[] _points;
    private readonly int[] _contourEnds;

    /// <summary>
    /// 新建一个轮廓。
    /// </summary>
    /// <param name="points">全部点。</param>
    /// <param name="contourEnds">每条轮廓最后一个点的下标，严格递增。</param>
    public GlyphOutline(GlyphPoint[] points, int[] contourEnds)
    {
        _points = Check.NotNull(points);
        _contourEnds = Check.NotNull(contourEnds);
    }

    /// <summary>没有轮廓的字形（空格之类）。</summary>
    public static GlyphOutline Empty { get; } = new([], []);

    /// <summary>全部点。</summary>
    public ReadOnlySpan<GlyphPoint> Points => _points;

    /// <summary>每条轮廓最后一个点的下标。</summary>
    public ReadOnlySpan<int> ContourEnds => _contourEnds;
}
