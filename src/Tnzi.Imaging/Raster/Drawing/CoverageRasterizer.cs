namespace Tnzi.Imaging.Raster;

/// <summary>
/// 抗锯齿扫描线光栅化：把若干闭合多边形变成逐像素的覆盖率，按非零环绕规则合并。
/// </summary>
/// <remarks>
/// <para>
/// <b>算法</b>：带符号面积累加（stb_truetype v2、font-rs、FreeType 灰度光栅器都是这一类）。
/// 每条边只碰它经过的格子：对每一行，边在这一行里扫过的那一段把「它右侧的面积」以差分的形式写进累加缓冲：
/// 格子 j 记的是「覆盖率(j) - 覆盖率(j - 1)」，于是一行从左到右求前缀和，就得到每个格子被这条边右侧覆盖的
/// 带符号面积（方向向下为正、向上为负）。所有边写进同一个缓冲，前缀和就是带符号面积之和，
/// 也就是抗锯齿版本的环绕数。
/// </para>
/// <para>
/// <b>非零规则</b>：覆盖率 = min(1, |前缀和|)。同向重叠的两个形状前缀和是 2，夹到 1，不会「比满还满」；
/// 反向的内轮廓（字形里的洞）与外轮廓相加为 0，洞是空的。描边时所有片段都按同一方向加入，重叠处同样不抵消。
/// </para>
/// <para>
/// <b>开销有界</b>：裁剪框（形状外接矩形与图像的交集）在构造时就定了，所有工作都只在框内。
/// 边在加入时先按 y 裁到框内（框外的行用不到它），再按 x 处理：框左侧的部分投影到框的左边界上
/// （它对右边所有格子的贡献只取决于它在这一行的竖直跨度，投影后完全相同），框右侧的部分投影到右边界外的那一列
/// （它只影响更右的格子，而那些格子不画）。所以坐标是 1e7 还是 1e30 都不影响循环次数：
/// 每条边的工作量不超过它在框内经过的格子数。累加缓冲按 64 行一条带复用，内存与框宽成正比，与框高无关。
/// </para>
/// <para>不是线程安全的；一次绘制用一个实例。</para>
/// </remarks>
internal sealed class CoverageRasterizer
{
    /// <summary>一条带的行数：累加缓冲 = (框宽 + 2) × 这么多行。</summary>
    private const int BandHeight = 64;

    /// <summary>
    /// 低于它的覆盖率当作 0：那是浮点累加的残差（本该恰好抵消的边），不是形状真正盖到的面积。
    /// </summary>
    private const float CoverageEpsilon = 1e-5f;

    private readonly Rectangle _clip;
    private readonly List<CoverageEdge> _edges = [];

    /// <summary>
    /// 新建一个只在 <paramref name="clip"/> 以内工作的光栅化器。
    /// </summary>
    /// <param name="clip">裁剪框（图像坐标），必须非空。</param>
    public CoverageRasterizer(Rectangle clip)
    {
        if (clip.Width <= 0 || clip.Height <= 0)
        {
            throw new ArgumentException("The clip rectangle must not be empty.", nameof(clip));
        }

        _clip = clip;
    }

    /// <summary>裁剪框（图像坐标）。</summary>
    public Rectangle Clip => _clip;

    /// <summary>
    /// 一组顶点的外接矩形；同时校验每个坐标都是有限数。
    /// </summary>
    /// <returns>没有任何顶点时为 <c>null</c>。</returns>
    /// <exception cref="ArgumentException">有 NaN 或无穷大的坐标（例如路径被一个坏矩阵变换过）。</exception>
    public static (double Left, double Top, double Right, double Bottom)? MeasureBounds(VectorPath path)
    {
        double left = double.PositiveInfinity, top = double.PositiveInfinity;
        double right = double.NegativeInfinity, bottom = double.NegativeInfinity;

        foreach (var figure in path.Figures)
        {
            foreach (var point in figure.Points)
            {
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                {
                    throw new ArgumentException($"Path coordinates must be finite numbers; got ({point.X}, {point.Y}).", nameof(path));
                }

                left = Math.Min(left, point.X);
                top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X);
                bottom = Math.Max(bottom, point.Y);
            }
        }

        return double.IsPositiveInfinity(left) ? null : (left, top, right, bottom);
    }

    /// <summary>
    /// 外接矩形向外扩 <paramref name="margin"/>、取整到像素后与 <paramref name="limit"/> 的交集。
    /// </summary>
    /// <returns>交集；不相交时为 <see cref="Rectangle.Empty"/>。全程用 double，巨大的坐标不会在转 int 时溢出。</returns>
    public static Rectangle ClipRegion((double Left, double Top, double Right, double Bottom) bounds, double margin, Rectangle limit)
    {
        var left = Math.Max(Math.Floor(bounds.Left - margin), limit.Left);
        var top = Math.Max(Math.Floor(bounds.Top - margin), limit.Top);
        var right = Math.Min(Math.Ceiling(bounds.Right + margin), limit.Right);
        var bottom = Math.Min(Math.Ceiling(bounds.Bottom + margin), limit.Bottom);

        if (!(left < right) || !(top < bottom))
        {
            return Rectangle.Empty;
        }

        return Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom);
    }

    /// <summary>
    /// 加一个多边形（最后一个顶点连回第一个；开放的折线也按闭合处理）。
    /// </summary>
    /// <param name="points">顶点（图像坐标）。少于两个时什么都不做。</param>
    /// <param name="reverse">按相反方向加入（描边时用来让所有片段同向）。</param>
    public void AddPolygon(ReadOnlySpan<Vector2> points, bool reverse = false)
    {
        if (points.Length < 2)
        {
            return;
        }

        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            if (reverse)
            {
                (a, b) = (b, a);
            }

            AddSegment(a.X - (double)_clip.X, a.Y - (double)_clip.Y, b.X - (double)_clip.X, b.Y - (double)_clip.Y);
        }
    }

    /// <summary>
    /// 光栅化所有已加入的多边形，逐行把覆盖率交给 <paramref name="handler"/>。
    /// </summary>
    /// <remarks>
    /// 每行只报被边碰过的那一段：段外的格子要么在所有边左侧（覆盖率 0），要么在所有边右侧
    /// （闭合多边形在一行里的竖直跨度正负相消，前缀和回到 0）。
    /// </remarks>
    public void Render(CoverageRowHandler handler)
    {
        Check.NotNull(handler);
        if (_edges.Count == 0)
        {
            return;
        }

        _edges.Sort(static (a, b) => a.Top.CompareTo(b.Top));

        var width = _clip.Width;
        var stride = width + 2;
        var bandRows = Math.Min(BandHeight, _clip.Height);
        var area = new float[stride * bandRows];
        var rowMin = new int[bandRows];
        var rowMax = new int[bandRows];
        var coverage = new float[width];
        var active = new List<int>();
        var next = 0;

        for (var bandTop = 0; bandTop < _clip.Height; bandTop += BandHeight)
        {
            var bandBottom = Math.Min(_clip.Height, bandTop + BandHeight);
            rowMin.AsSpan().Fill(int.MaxValue);
            rowMax.AsSpan().Fill(-1);

            while (next < _edges.Count && _edges[next].Top < bandBottom)
            {
                active.Add(next++);
            }

            var kept = 0;
            for (var i = 0; i < active.Count; i++)
            {
                var index = active[i];
                var edge = _edges[index];
                RasterizeEdge(edge, bandTop, bandBottom, area, stride, rowMin, rowMax);
                if (edge.Bottom > bandBottom)
                {
                    active[kept++] = index;
                }
            }

            active.RemoveRange(kept, active.Count - kept);

            for (var row = 0; row < bandBottom - bandTop; row++)
            {
                EmitRow(row, bandTop, area.AsSpan(row * stride, stride), rowMin[row], rowMax[row], coverage, handler);
            }
        }
    }

    /// <summary>
    /// 把一行累加缓冲做前缀和、换成覆盖率交出去，同时把碰过的格子清零留给下一条带。
    /// </summary>
    private void EmitRow(int row, int bandTop, Span<float> area, int first, int last, float[] coverage, CoverageRowHandler handler)
    {
        if (last < 0)
        {
            return;
        }

        var visibleLast = Math.Min(last, _clip.Width - 1);
        var accumulated = 0f;
        for (var x = first; x <= visibleLast; x++)
        {
            accumulated += area[x];
            var value = Math.Min(1f, Math.Abs(accumulated));
            coverage[x - first] = value < CoverageEpsilon ? 0f : value;
        }

        area[first..(last + 1)].Clear();

        if (first <= visibleLast)
        {
            handler(_clip.Y + bandTop + row, _clip.X + first, coverage.AsSpan(0, visibleLast - first + 1));
        }
    }

    /// <summary>
    /// 收一条线段（裁剪框局部坐标）：按 y 裁到框内，按 x 在框的左右边界处切开，框外的部分投影到边界上。
    /// </summary>
    private void AddSegment(double x0, double y0, double x1, double y1)
    {
        var height = (double)_clip.Height;
        if (y0 == y1 || Math.Max(y0, y1) <= 0d || Math.Min(y0, y1) >= height)
        {
            return;
        }

        // 端点按 y 夹到 [0, 框高]：框外的行用不到这条边，而一行里的贡献只取决于边在这一行里的那一段。
        if (y0 < 0d)
        {
            (x0, y0) = (PointOnLineAtY(x0, y0, x1, y1, 0d), 0d);
        }
        else if (y0 > height)
        {
            (x0, y0) = (PointOnLineAtY(x0, y0, x1, y1, height), height);
        }

        if (y1 < 0d)
        {
            (x1, y1) = (PointOnLineAtY(x0, y0, x1, y1, 0d), 0d);
        }
        else if (y1 > height)
        {
            (x1, y1) = (PointOnLineAtY(x0, y0, x1, y1, height), height);
        }

        // 在 x = 0 与 x = 框宽 处切开（最多切两刀），各段分别投影。
        var width = (double)_clip.Width;
        var cutLeft = CrossingParameter(x0, x1, 0d);
        var cutRight = CrossingParameter(x0, x1, width);
        var firstCut = Math.Min(cutLeft, cutRight);
        var secondCut = Math.Max(cutLeft, cutRight);

        var startT = 0d;
        foreach (var endT in (ReadOnlySpan<double>)[firstCut, secondCut, 1d])
        {
            if (endT <= startT)
            {
                continue;
            }

            AddProjectedPiece(x0, y0, x1, y1, startT, endT, width);
            startT = endT;
        }
    }

    /// <summary>
    /// 线段在参数 [<paramref name="startT"/>, <paramref name="endT"/>] 上的那一段：整段在框左侧的压到 x = 0，
    /// 在右侧的压到 x = 框宽，框内的原样（夹一下吸收舍入误差）。
    /// </summary>
    private void AddProjectedPiece(double x0, double y0, double x1, double y1, double startT, double endT, double width)
    {
        var ax = x0 + ((x1 - x0) * startT);
        var ay = y0 + ((y1 - y0) * startT);
        var bx = endT >= 1d ? x1 : x0 + ((x1 - x0) * endT);
        var by = endT >= 1d ? y1 : y0 + ((y1 - y0) * endT);

        if (ay == by)
        {
            return;
        }

        var middle = (ax + bx) / 2d;
        if (middle <= 0d)
        {
            ax = bx = 0d;
        }
        else if (middle >= width)
        {
            ax = bx = width;
        }
        else
        {
            ax = Math.Clamp(ax, 0d, width);
            bx = Math.Clamp(bx, 0d, width);
        }

        _edges.Add(new CoverageEdge(ax, ay, bx, by));
    }

    /// <summary>
    /// 把一条边在这条带 [<paramref name="bandTop"/>, <paramref name="bandBottom"/>) 里的部分逐行写进累加缓冲。
    /// </summary>
    private static void RasterizeEdge(CoverageEdge edge, int bandTop, int bandBottom, float[] area, int stride, int[] rowMin, int[] rowMax)
    {
        var (x0, y0, x1, y1) = (edge.X0, edge.Y0, edge.X1, edge.Y1);
        var direction = 1d;
        if (y0 > y1)
        {
            (x0, y0, x1, y1) = (x1, y1, x0, y0);
            direction = -1d;
        }

        var start = Math.Max(y0, bandTop);
        var end = Math.Min(y1, bandBottom);
        if (!(start < end))
        {
            return;
        }

        var slope = (x1 - x0) / (y1 - y0);
        var firstRow = (int)Math.Floor(start);
        var lastRow = (int)Math.Ceiling(end) - 1;
        var width = stride - 2;

        for (var row = firstRow; row <= lastRow; row++)
        {
            var top = Math.Max(row, start);
            var bottom = Math.Min(row + 1, end);
            if (!(top < bottom))
            {
                continue;
            }

            var xTop = x0 + ((top - y0) * slope);
            var xBottom = x0 + ((bottom - y0) * slope);
            var local = row - bandTop;
            var (first, last) = AccumulateRow(area.AsSpan(local * stride, stride), width, xTop, xBottom, direction * (bottom - top));

            rowMin[local] = Math.Min(rowMin[local], first);
            rowMax[local] = Math.Max(rowMax[local], last);
        }
    }

    /// <summary>
    /// 一条边在一行里的那一段（x 从 <paramref name="xa"/> 到 <paramref name="xb"/>，带符号的竖直跨度
    /// <paramref name="span"/>）写进这一行的差分缓冲。
    /// </summary>
    /// <returns>碰到的第一个与最后一个格子。</returns>
    /// <remarks>
    /// 格子 j 被「边右侧」覆盖的面积是 span·∫ clamp(j + 1 - x(y), 0, 1) dy。边在这一行里是直线，换元成对 x 积分后：
    /// 覆盖(j) = span / (xr - xl) · (H(xr - j) - H(xl - j))，其中 H(u) = u（u ≤ 0）、u - u²/2（0 &lt; u &lt; 1）、1/2（u ≥ 1）
    /// 是 clamp(1 - u, 0, 1) 的原函数。落在同一个格子里时退化为 span·(j + 1 - x 的平均值)。
    /// 缓冲里记相邻两格之差，最后一格之后补上 span - 覆盖(最后一格)，于是前缀和在边的右侧恰好是 span。
    /// </remarks>
    private static (int First, int Last) AccumulateRow(Span<float> area, int width, double xa, double xb, double span)
    {
        var left = Math.Clamp(Math.Min(xa, xb), 0d, width);
        var right = Math.Clamp(Math.Max(xa, xb), 0d, width);
        var firstCell = (int)left;
        var lastCell = (int)right;

        if (firstCell == lastCell)
        {
            var covered = span * (firstCell + 1 - ((left + right) / 2d));
            area[firstCell] += (float)covered;
            area[firstCell + 1] += (float)(span - covered);
            return (firstCell, firstCell + 1);
        }

        var scale = span / (right - left);
        var previous = 0d;
        for (var cell = firstCell; cell <= lastCell; cell++)
        {
            var covered = scale * (CoverageIntegral(right - cell) - CoverageIntegral(left - cell));
            area[cell] += (float)(covered - previous);
            previous = covered;
        }

        area[lastCell + 1] += (float)(span - previous);
        return (firstCell, lastCell + 1);
    }

    /// <summary>clamp(1 - u, 0, 1) 的原函数（取 H(0) = 0）。</summary>
    private static double CoverageIntegral(double u)
    {
        if (u <= 0d)
        {
            return u;
        }

        return u >= 1d ? 0.5d : u - (u * u / 2d);
    }

    /// <summary>直线 (x0, y0)-(x1, y1) 在 y = <paramref name="y"/> 处的 x。</summary>
    private static double PointOnLineAtY(double x0, double y0, double x1, double y1, double y) =>
        x0 + ((x1 - x0) * (y - y0) / (y1 - y0));

    /// <summary>线段从 <paramref name="x0"/> 走到 <paramref name="x1"/> 时严格穿过 x = <paramref name="x"/> 的参数；不穿过时为 1（不切）。</summary>
    private static double CrossingParameter(double x0, double x1, double x)
    {
        if ((x0 < x && x1 > x) || (x0 > x && x1 < x))
        {
            return (x - x0) / (x1 - x0);
        }

        return 1d;
    }
}
