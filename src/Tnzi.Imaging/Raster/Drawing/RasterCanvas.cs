namespace Tnzi.Imaging.Raster;

/// <summary>
/// 在一张 <see cref="RasterImage"/> 上就地作画：填充、描边、画线、贴图。
/// </summary>
/// <remarks>
/// <para>
/// 坐标系与位图一致：原点在左上角，x 向右、y 向下，单位是像素，像素 (x, y) 占据 [x, x+1)×[y, y+1)。
/// 所以一个顶点都在整数上、与坐标轴对齐的矩形恰好填满它围住的那些像素，边缘没有半透明的过渡。
/// </para>
/// <para>
/// 形状按非零环绕规则抗锯齿填充（见 <see cref="CoverageRasterizer"/>），颜色按源覆盖（source-over）混合：
/// 源的有效不透明度 = 覆盖率 × 不透明度 × 源 alpha（见 <see cref="PixelBlender"/>）。
/// 所有工作都只在形状外接矩形与图像的交集里进行：画在图外的部分没有开销，坐标再大也不会放大循环或分配。
/// </para>
/// <para>不是线程安全的：同一张图同一时间只能有一个画布在画。</para>
/// </remarks>
[ExperimentalApi(Reason = "Vector drawing covers what the framework draws today (paths, solid and linear brushes); its surface may still change")]
public sealed class RasterCanvas
{
    /// <summary>
    /// 在 <paramref name="image"/> 上作画（就地修改它的像素）。
    /// </summary>
    /// <param name="image">目标图。</param>
    public RasterCanvas(RasterImage image)
    {
        Image = Check.NotNull(image);
    }

    /// <summary>目标图。</summary>
    public RasterImage Image { get; }

    /// <summary>
    /// 用 <paramref name="color"/> 覆盖每一个像素（直接写入，不与原有内容混合）。
    /// </summary>
    public void Clear(Rgba32 color) => Image.GetPixelSpan().Fill(color);

    /// <summary>
    /// 填充一个矩形。
    /// </summary>
    /// <param name="color">颜色。</param>
    /// <param name="rectangle">矩形（像素坐标，可以有小数，宽高为负时按反方向）。</param>
    public void FillRectangle(Rgba32 color, RectangleF rectangle)
    {
        if (!float.IsFinite(rectangle.X) || !float.IsFinite(rectangle.Y) || !float.IsFinite(rectangle.Width) || !float.IsFinite(rectangle.Height))
        {
            throw new ArgumentException($"Rectangle coordinates must be finite numbers; got {rectangle}.", nameof(rectangle));
        }

        double left = rectangle.X, top = rectangle.Y;
        double right = left + rectangle.Width, bottom = top + rectangle.Height;
        var clip = CoverageRasterizer.ClipRegion((Math.Min(left, right), Math.Min(top, bottom), Math.Max(left, right), Math.Max(top, bottom)), 0d, Image.Bounds);
        if (clip.IsEmpty)
        {
            return;
        }

        var rasterizer = new CoverageRasterizer(clip);
        rasterizer.AddPolygon(
        [
            new Vector2(rectangle.Left, rectangle.Top),
            new Vector2(rectangle.Right, rectangle.Top),
            new Vector2(rectangle.Right, rectangle.Bottom),
            new Vector2(rectangle.Left, rectangle.Bottom)
        ]);
        Paint(rasterizer, new SolidBrush(color));
    }

    /// <summary>
    /// 用纯色填充一条路径（非零环绕；开放的折线按闭合处理）。
    /// </summary>
    public void FillPath(Rgba32 color, VectorPath path) => FillPath(new SolidBrush(color), path);

    /// <summary>
    /// 用画刷填充一条路径（非零环绕；开放的折线按闭合处理）。
    /// </summary>
    /// <param name="brush">画刷。</param>
    /// <param name="path">路径（图像坐标）。</param>
    public void FillPath(Brush brush, VectorPath path)
    {
        Check.NotNull(brush);
        Check.NotNull(path);

        var rasterizer = CreateRasterizer(path, 0d, Image.Bounds);
        if (rasterizer is null)
        {
            return;
        }

        foreach (var figure in path.Figures)
        {
            rasterizer.AddPolygon(figure.Points);
        }

        Paint(rasterizer, brush);
    }

    /// <summary>
    /// 描边一条路径：拐角圆角、开放折线两端平头；闭合的折线画回到起点的那一段，开放的不画。
    /// </summary>
    /// <param name="color">颜色。</param>
    /// <param name="width">线宽（像素），必须是正的有限数。</param>
    /// <param name="path">路径（图像坐标）。</param>
    /// <remarks>整条描边作为一个形状光栅化，各段重叠的地方只混合一次，半透明的线在拐角处不会变深。</remarks>
    public void StrokePath(Rgba32 color, float width, VectorPath path)
    {
        EnsureValidWidth(width);
        Check.NotNull(path);

        // 四边形与圆角都在顶点外扩半个线宽以内，外接矩形按这个扩。
        var rasterizer = CreateRasterizer(path, width / 2d, Image.Bounds);
        if (rasterizer is null)
        {
            return;
        }

        StrokeGeometry.AddStroke(rasterizer, path, width);
        Paint(rasterizer, new SolidBrush(color));
    }

    /// <summary>
    /// 画一条线段（两端平头）。
    /// </summary>
    /// <param name="color">颜色。</param>
    /// <param name="width">线宽（像素），必须是正的有限数。</param>
    /// <param name="start">起点。</param>
    /// <param name="end">终点；与起点重合时什么都不画。</param>
    public void DrawLine(Rgba32 color, float width, PointF start, PointF end)
    {
        EnsureValidWidth(width);
        StrokePath(color, width, new PathBuilder().MoveTo(start).LineTo(end).Build());
    }

    /// <summary>
    /// 把 <paramref name="source"/> 贴到 <paramref name="location"/>（源图左上角落在目标图的这个像素上），
    /// 按源 alpha × <paramref name="opacity"/> 混合；落在目标图外的部分丢弃。
    /// </summary>
    /// <param name="source">源图；可以是目标图自己（会先复制一份再贴）。</param>
    /// <param name="location">源图左上角在目标图里的位置，可以为负。</param>
    /// <param name="opacity">整体不透明度，0..1。</param>
    public void DrawImage(RasterImage source, Point location, float opacity = 1f)
    {
        Check.NotNull(source);
        Check.InRange(opacity, 0f, 1f);

        var overlap = Placement(source, location);
        if (overlap.IsEmpty || opacity == 0f)
        {
            return;
        }

        source = ReferenceEquals(source, Image) ? source.Clone() : source;
        for (var y = overlap.Top; y < overlap.Bottom; y++)
        {
            var from = source.GetRowSpan(y - location.Y).Slice(overlap.Left - location.X, overlap.Width);
            var to = Image.GetRowSpan(y).Slice(overlap.Left, overlap.Width);
            for (var x = 0; x < to.Length; x++)
            {
                to[x] = PixelBlender.SourceOver(to[x], from[x], opacity);
            }
        }
    }

    /// <summary>
    /// 把 <paramref name="source"/> 贴到 <paramref name="location"/>，但只贴在裁剪路径 <paramref name="clip"/> 覆盖到的像素上，
    /// 并按裁剪路径的抗锯齿覆盖率加权（边缘柔和，不是锯齿状的硬裁）。
    /// </summary>
    /// <param name="source">源图；可以是目标图自己（会先复制一份再贴）。</param>
    /// <param name="location">源图左上角在目标图里的位置，可以为负。</param>
    /// <param name="clip">裁剪路径，用<b>目标图</b>坐标（非零环绕；开放的折线按闭合处理）。</param>
    /// <param name="opacity">整体不透明度，0..1。</param>
    public void DrawImage(RasterImage source, Point location, VectorPath clip, float opacity = 1f)
    {
        Check.NotNull(source);
        Check.NotNull(clip);
        Check.InRange(opacity, 0f, 1f);

        var overlap = Placement(source, location);
        if (overlap.IsEmpty || opacity == 0f)
        {
            return;
        }

        var rasterizer = CreateRasterizer(clip, 0d, overlap);
        if (rasterizer is null)
        {
            return;
        }

        foreach (var figure in clip.Figures)
        {
            rasterizer.AddPolygon(figure.Points);
        }

        source = ReferenceEquals(source, Image) ? source.Clone() : source;
        rasterizer.Render((y, x, coverage) =>
        {
            var from = source.GetRowSpan(y - location.Y).Slice(x - location.X, coverage.Length);
            var to = Image.GetRowSpan(y).Slice(x, coverage.Length);
            for (var i = 0; i < to.Length; i++)
            {
                if (coverage[i] > 0f)
                {
                    to[i] = PixelBlender.SourceOver(to[i], from[i], coverage[i] * opacity);
                }
            }
        });
    }

    /// <summary>
    /// 为一条路径建光栅化器：裁剪框 = 路径外接矩形外扩 <paramref name="margin"/> 后与 <paramref name="limit"/> 的交集。
    /// </summary>
    /// <returns>路径为空或完全落在 <paramref name="limit"/> 之外时为 <c>null</c>（什么都不用画）。</returns>
    private static CoverageRasterizer? CreateRasterizer(VectorPath path, double margin, Rectangle limit)
    {
        var bounds = CoverageRasterizer.MeasureBounds(path);
        if (bounds is null)
        {
            return null;
        }

        var clip = CoverageRasterizer.ClipRegion(bounds.Value, margin, limit);
        return clip.IsEmpty ? null : new CoverageRasterizer(clip);
    }

    /// <summary>按覆盖率把画刷的颜色混合进目标图。</summary>
    private void Paint(CoverageRasterizer rasterizer, Brush brush)
    {
        var colors = new Rgba32[rasterizer.Clip.Width];
        rasterizer.Render((y, x, coverage) =>
        {
            var row = Image.GetRowSpan(y).Slice(x, coverage.Length);
            var span = colors.AsSpan(0, coverage.Length);
            brush.GetColors(x, y, span);
            for (var i = 0; i < row.Length; i++)
            {
                if (coverage[i] > 0f)
                {
                    row[i] = PixelBlender.SourceOver(row[i], span[i], coverage[i]);
                }
            }
        });
    }

    /// <summary>源图贴在 <paramref name="location"/> 时与目标图重叠的矩形（目标图坐标）；用 long 算，位置再极端也不溢出。</summary>
    private Rectangle Placement(RasterImage source, Point location)
    {
        var left = Math.Max(0L, location.X);
        var top = Math.Max(0L, location.Y);
        var right = Math.Min(Image.Width, (long)location.X + source.Width);
        var bottom = Math.Min(Image.Height, (long)location.Y + source.Height);

        return left < right && top < bottom
            ? Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom)
            : Rectangle.Empty;
    }

    private static void EnsureValidWidth(float width)
    {
        if (!(width > 0f) || !float.IsFinite(width))
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The stroke width must be a positive finite number.");
        }
    }
}
