namespace Tnzi.Imaging.Raster;

/// <summary>
/// 把一条路径的描边变成若干个填充多边形，交给 <see cref="CoverageRasterizer"/>。
/// </summary>
/// <remarks>
/// <para>
/// 每一段线段变成一个宽为线宽、两端平齐的四边形；相邻两段之间的拐角补一块圆角（以顶点为圆心、
/// 半线宽为半径、只覆盖拐角外侧那道缺口的扇形）。<b>拐角一律圆角，开放折线的两端平头（butt）</b>：
/// 圆角在任何拐角角度下都没有尖刺（斜接要设上限、斜切会在锐角处缺一块），平头则让一条直线
/// 恰好覆盖它的长度，不向两端多出半个线宽。闭合的折线把回到起点的那一段也画上，并在起点处同样补圆角；
/// 开放的不画那一段。
/// </para>
/// <para>
/// 所有片段都按同一方向（正面积）加入，于是片段之间的重叠在非零规则下是「仍被覆盖」，不会互相抵消成洞。
/// </para>
/// </remarks>
internal static class StrokeGeometry
{
    /// <summary>圆角折线化的容差（像素）：弦离真实圆弧不超过它。</summary>
    private const float JoinTolerance = 0.1f;

    /// <summary>
    /// 一个圆角最多用多少段折线。
    /// </summary>
    /// <remarks>线宽来自调用方，段数随半径增长；有了上限，一个巨大的线宽也只是一个有界的多边形。</remarks>
    private const int MaxJoinSegments = 128;

    /// <summary>两段方向差小于它（弧度）就视为共线，不补圆角：缺口比浮点误差还小。</summary>
    private const double CollinearAngle = 1e-6;

    /// <summary>
    /// 把 <paramref name="path"/> 以线宽 <paramref name="width"/> 描边的全部片段加进光栅化器。
    /// </summary>
    public static void AddStroke(CoverageRasterizer rasterizer, VectorPath path, float width)
    {
        var halfWidth = width / 2f;
        Span<Vector2> quad = stackalloc Vector2[4];
        var joinBuffer = new Vector2[MaxJoinSegments + 2];

        foreach (var figure in path.Figures)
        {
            var points = WithoutRepeatedPoints(figure.Points, figure.IsClosed);
            if (points.Length < 2)
            {
                continue;
            }

            // 只有两个顶点的「闭合」折线，回程那一段与去程重合，再画一遍不改变覆盖，按开放处理。
            var closed = figure.IsClosed && points.Length > 2;
            var segmentCount = closed ? points.Length : points.Length - 1;

            for (var i = 0; i < segmentCount; i++)
            {
                AddSegmentQuad(rasterizer, points[i], points[(i + 1) % points.Length], halfWidth, quad);
            }

            var firstJoin = closed ? 0 : 1;
            var lastJoin = closed ? points.Length - 1 : points.Length - 2;
            for (var i = firstJoin; i <= lastJoin; i++)
            {
                var previous = points[(i - 1 + points.Length) % points.Length];
                var next = points[(i + 1) % points.Length];
                AddRoundJoin(rasterizer, previous, points[i], next, halfWidth, joinBuffer);
            }
        }
    }

    /// <summary>
    /// 去掉相邻重复的顶点（以及闭合折线末尾与起点重合的顶点）：零长度的段没有方向，拐角就无从算起。
    /// </summary>
    private static Vector2[] WithoutRepeatedPoints(ReadOnlySpan<Vector2> points, bool closed)
    {
        var result = new List<Vector2>(points.Length);
        foreach (var point in points)
        {
            if (result.Count == 0 || result[^1] != point)
            {
                result.Add(point);
            }
        }

        while (closed && result.Count > 1 && result[^1] == result[0])
        {
            result.RemoveAt(result.Count - 1);
        }

        return [.. result];
    }

    /// <summary>一段线段的四边形：两端平齐，宽为线宽。</summary>
    private static void AddSegmentQuad(CoverageRasterizer rasterizer, Vector2 start, Vector2 end, float halfWidth, Span<Vector2> quad)
    {
        var normal = UnitNormal(UnitDirection(start, end)) * halfWidth;
        quad[0] = start + normal;
        quad[1] = end + normal;
        quad[2] = end - normal;
        quad[3] = start - normal;
        AddPositive(rasterizer, quad);
    }

    /// <summary>
    /// 顶点 <paramref name="vertex"/> 处的圆角：只补拐角外侧两个四边形端面之间的扇形缺口。
    /// </summary>
    /// <remarks>
    /// 入射方向 u0、出射方向 u1，转角 θ = atan2(u0 × u1, u0 · u1)。θ &gt; 0 时折线向法线 n = rot90(u) 一侧拐，
    /// 外侧是 -n；反之外侧是 +n。扇形从外侧的 n0 端点转 θ 到外侧的 n1 端点，两个端点就是两个四边形的角，
    /// 所以扇形与四边形严丝合缝。调头（θ = ±π）时补的是一个半圆，正好是那一端的圆头。
    /// </remarks>
    private static void AddRoundJoin(CoverageRasterizer rasterizer, Vector2 previous, Vector2 vertex, Vector2 next, float halfWidth, Vector2[] buffer)
    {
        var incoming = UnitDirection(previous, vertex);
        var outgoing = UnitDirection(vertex, next);
        var cross = ((double)incoming.X * outgoing.Y) - ((double)incoming.Y * outgoing.X);
        var dot = ((double)incoming.X * outgoing.X) + ((double)incoming.Y * outgoing.Y);
        var turn = Math.Atan2(cross, dot);
        if (Math.Abs(turn) < CollinearAngle || !double.IsFinite(turn))
        {
            return;
        }

        var side = turn > 0 ? -1f : 1f;
        var from = UnitNormal(incoming) * (halfWidth * side);
        var to = UnitNormal(outgoing) * (halfWidth * side);

        // 弦高 r·(1 - cos(φ/2)) ≤ 容差 ⇒ 每段最多扫过 2·acos(1 - 容差/r)。
        var maxStep = halfWidth > JoinTolerance ? 2d * Math.Acos(1d - (JoinTolerance / halfWidth)) : Math.PI / 2d;
        var segments = (int)Math.Clamp(Math.Ceiling(Math.Abs(turn) / maxStep), 1d, MaxJoinSegments);

        var startAngle = Math.Atan2(from.Y, from.X);
        buffer[0] = vertex;
        buffer[1] = vertex + from;
        for (var i = 1; i < segments; i++)
        {
            var angle = startAngle + (turn * i / segments);
            buffer[i + 1] = vertex + new Vector2((float)(halfWidth * Math.Cos(angle)), (float)(halfWidth * Math.Sin(angle)));
        }

        buffer[segments + 1] = vertex + to;
        AddPositive(rasterizer, buffer.AsSpan(0, segments + 2));
    }

    /// <summary>以正面积方向加入一个多边形（面积为 0 的退化多边形不加）。</summary>
    private static void AddPositive(CoverageRasterizer rasterizer, ReadOnlySpan<Vector2> polygon)
    {
        // 相对第一个顶点算：坐标很大（例如 1e7）而多边形很小时，直接用绝对坐标做鞋带公式会把面积抵消在舍入误差里。
        var origin = polygon[0];
        double twiceArea = 0;
        for (var i = 1; i < polygon.Length - 1; i++)
        {
            double ax = polygon[i].X - (double)origin.X, ay = polygon[i].Y - (double)origin.Y;
            double bx = polygon[i + 1].X - (double)origin.X, by = polygon[i + 1].Y - (double)origin.Y;
            twiceArea += (ax * by) - (bx * ay);
        }

        if (twiceArea != 0d && double.IsFinite(twiceArea))
        {
            rasterizer.AddPolygon(polygon, reverse: twiceArea < 0d);
        }
    }

    /// <summary>
    /// 从 <paramref name="from"/> 指向 <paramref name="to"/> 的单位向量，用 double 算：
    /// 坐标接近 float 上限时，差值的平方在 float 里会溢出成无穷大，归一化就成了 NaN。
    /// </summary>
    private static Vector2 UnitDirection(Vector2 from, Vector2 to)
    {
        var dx = (double)to.X - from.X;
        var dy = (double)to.Y - from.Y;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        return new Vector2((float)(dx / length), (float)(dy / length));
    }

    /// <summary>单位向量 <paramref name="unit"/> 转 90° 后的法线。</summary>
    private static Vector2 UnitNormal(Vector2 unit) => new(-unit.Y, unit.X);
}
