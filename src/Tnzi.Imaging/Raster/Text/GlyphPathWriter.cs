namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 把 TrueType 轮廓（字体单位，y 向上）写进 <see cref="PathBuilder"/>（像素，y 向下）。
/// </summary>
/// <remarks>
/// <para>
/// TrueType 轮廓是二次 B 样条：曲线上的点是端点，曲线外的点是二次贝塞尔的控制点；两个相邻的曲线外点之间
/// 隐含一个落在它们中点的曲线上的点。一条轮廓可以从曲线外的点开始：这时从最后一个点起笔（若它在曲线上），
/// 否则从第一个与最后一个点的中点起笔。每条轮廓都闭合。
/// </para>
/// <para>
/// 坐标变换：x = 笔位 x + 字体 x × 缩放，y = 基线 y - 字体 y × 缩放（字体 y 向上，位图 y 向下）。
/// 翻转让外轮廓与洞的绕向一起反过来，两者仍然相反，非零环绕填充照样把洞留空。
/// </para>
/// <para>
/// 每个字形有 <see cref="FontLimits.MaxFlattenedPointsPerGlyph"/> 个顶点的预算，画每一笔之前扣除：
/// 曲线又多又弯的恶意字形在分配之前就被拒绝，整条文字路径的顶点数与字数成正比。
/// </para>
/// </remarks>
internal static class GlyphPathWriter
{
    /// <summary>
    /// 字形路径的展平容差（像素）。<see cref="Font"/> 用它新建 <see cref="PathBuilder"/>，顶点预算按同一个值估算。
    /// </summary>
    public const float FlatteningTolerance = PathBuilder.DefaultFlatteningTolerance;

    /// <summary>
    /// 把一个字形的全部轮廓写进路径。
    /// </summary>
    /// <param name="builder">路径构建器。</param>
    /// <param name="outline">字形轮廓。</param>
    /// <param name="scale">字体单位到像素的缩放（字号 / unitsPerEm）。</param>
    /// <param name="penX">笔位 x（像素）。</param>
    /// <param name="baselineY">基线 y（像素）。</param>
    /// <exception cref="FontFormatException">字形展平之后会超过 <see cref="FontLimits.MaxFlattenedPointsPerGlyph"/> 个顶点。</exception>
    public static void Append(PathBuilder builder, GlyphOutline outline, float scale, float penX, float baselineY)
    {
        var points = outline.Points;
        var budget = (double)FontLimits.MaxFlattenedPointsPerGlyph;
        var start = 0;
        foreach (var end in outline.ContourEnds)
        {
            AppendContour(builder, points[start..(end + 1)], scale, penX, baselineY, ref budget);
            start = end + 1;
        }
    }

    private static void AppendContour(PathBuilder builder, ReadOnlySpan<GlyphPoint> contour, float scale, float penX, float baselineY, ref double budget)
    {
        if (contour.IsEmpty)
        {
            return;
        }

        PointF ToPixel(GlyphPoint point) => new(penX + (point.X * scale), baselineY - (point.Y * scale));

        var first = contour[0];
        var last = contour[^1];

        // 起笔点必须在曲线上。
        PointF startPoint;
        ReadOnlySpan<GlyphPoint> rest;
        if (first.OnCurve)
        {
            startPoint = ToPixel(first);
            rest = contour[1..];
        }
        else if (last.OnCurve)
        {
            startPoint = ToPixel(last);
            rest = contour[..^1];
        }
        else
        {
            startPoint = Midpoint(ToPixel(first), ToPixel(last));
            rest = contour;
        }

        Spend(ref budget, 1);
        builder.MoveTo(startPoint);
        var current = startPoint;

        PointF? control = null;
        foreach (var point in rest)
        {
            var pixel = ToPixel(point);
            if (point.OnCurve)
            {
                if (control is { } c)
                {
                    Quadratic(builder, ref current, c, pixel, ref budget);
                    control = null;
                }
                else
                {
                    Line(builder, ref current, pixel, ref budget);
                }
            }
            else
            {
                if (control is { } c)
                {
                    // 两个相邻的曲线外点：中点是隐含的曲线上的点。
                    Quadratic(builder, ref current, c, Midpoint(c, pixel), ref budget);
                }

                control = pixel;
            }
        }

        if (control is { } closing)
        {
            Quadratic(builder, ref current, closing, startPoint, ref budget);
        }
        else
        {
            Line(builder, ref current, startPoint, ref budget);
        }

        builder.CloseFigure();
    }

    private static void Line(PathBuilder builder, ref PointF current, PointF end, ref double budget)
    {
        Spend(ref budget, 1);
        builder.LineTo(end);
        current = end;
    }

    /// <summary>
    /// 画一段二次曲线；先按 <see cref="PathBuilder"/> 的展平公式估算它会变成多少段，从预算里扣掉，再画。
    /// </summary>
    /// <remarks>
    /// 均匀细分时二次曲线的最大偏差是 |p0 - 2p1 + p2| / (8n²)，偏差不超过容差需要
    /// n = ceil(sqrt(|p0 - 2p1 + p2| / (8 × 容差)))。这里不套 <see cref="PathBuilder"/> 每条曲线的段数上限，
    /// 估算只会偏大，所以预算总是先于实际分配用完。
    /// </remarks>
    private static void Quadratic(PathBuilder builder, ref PointF current, PointF control, PointF end, ref double budget)
    {
        var dx = (double)current.X - (2.0 * control.X) + end.X;
        var dy = (double)current.Y - (2.0 * control.Y) + end.Y;
        var deviation = Math.Sqrt((dx * dx) + (dy * dy));
        Spend(ref budget, Math.Max(1.0, Math.Ceiling(Math.Sqrt(deviation / (8.0 * FlatteningTolerance)))));

        builder.QuadraticBezierTo(control, end);
        current = end;
    }

    /// <summary>从字形的顶点预算里扣掉 <paramref name="points"/> 个；不够（或估算不是有限数）就拒绝这个字形。</summary>
    private static void Spend(ref double budget, double points)
    {
        budget -= points;
        if (!(budget >= 0))
        {
            throw new FontFormatException($"The glyph outline would flatten into more than {FontLimits.MaxFlattenedPointsPerGlyph} points.");
        }
    }

    private static PointF Midpoint(PointF a, PointF b) => new((a.X + b.X) / 2f, (a.Y + b.Y) / 2f);
}
