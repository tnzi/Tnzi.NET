namespace Tnzi.Imaging.Raster;

/// <summary>
/// 逐段构建 <see cref="VectorPath"/>：直线、二次与三次贝塞尔、椭圆弧；曲线在加入时就按容差展平成折线。
/// </summary>
/// <remarks>
/// <para>
/// 「当前折线」的规则：<see cref="MoveTo"/> 开始一段新折线；<see cref="AddLine"/> 与 <see cref="AddArc"/>
/// 的起点若不在当前点上，先用一段直线连过去（没有当前折线时则从那个起点开始）；
/// <see cref="CloseFigure"/> 把当前折线闭合，此后的第一笔开始新的一段。
/// <see cref="AddEllipse"/> 与 <see cref="AddRectangle"/> 各自是一段独立的闭合折线。
/// </para>
/// <para>
/// 角度一律是<b>度</b>，按位图坐标系（y 向下）计：0° 指向 +x，正角度顺时针转向 +y。
/// </para>
/// <para>不是线程安全的；一次构建用一个实例。</para>
/// </remarks>
[ExperimentalApi(Reason = "Vector drawing covers what the framework draws today (paths, solid and linear brushes); its surface may still change")]
public sealed class PathBuilder
{
    /// <summary>默认展平容差：0.25 像素，肉眼看不出折线。</summary>
    public const float DefaultFlatteningTolerance = 0.25f;

    /// <summary>
    /// 一条曲线最多展平成多少段。
    /// </summary>
    /// <remarks>
    /// 段数随尺寸增长（半径或控制点距离），没有上界的话，一个巨大的坐标就是一次巨大的分配。
    /// 这个数在容差 0.25 下足够画一个半径数万像素的圆而看不出折角。
    /// </remarks>
    private const int MaxSegmentsPerCurve = 4096;

    private readonly float _tolerance;
    private readonly List<PathFigure> _figures = [];
    private List<Vector2>? _current;

    /// <summary>
    /// 新建一个构建器。
    /// </summary>
    /// <param name="flatteningTolerance">曲线展平成折线时允许的最大偏差（像素），必须为正。</param>
    public PathBuilder(float flatteningTolerance = DefaultFlatteningTolerance)
    {
        if (!(flatteningTolerance > 0f) || float.IsInfinity(flatteningTolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(flatteningTolerance), flatteningTolerance, "The flattening tolerance must be a positive number.");
        }

        _tolerance = flatteningTolerance;
    }

    /// <summary>
    /// 结束当前折线（不闭合），从 <paramref name="point"/> 开始一段新的。
    /// </summary>
    public PathBuilder MoveTo(PointF point)
    {
        FinishCurrent(closed: false);
        _current = [ToVector(point)];
        return this;
    }

    /// <summary>
    /// 从当前点画直线到 <paramref name="point"/>；没有当前折线时等同于 <see cref="MoveTo"/>。
    /// </summary>
    public PathBuilder LineTo(PointF point)
    {
        if (_current is null)
        {
            return MoveTo(point);
        }

        Append(ToVector(point));
        return this;
    }

    /// <summary>
    /// 从当前点画二次贝塞尔曲线（TrueType 字形的轮廓就是这种曲线）。
    /// </summary>
    /// <param name="control">控制点。</param>
    /// <param name="end">终点。</param>
    public PathBuilder QuadraticBezierTo(PointF control, PointF end)
    {
        var p0 = RequireCurrentPoint();
        var p1 = ToVector(control);
        var p2 = ToVector(end);

        // 均匀细分时二次曲线的最大偏差是 |p0 - 2p1 + p2| / (8n²)。
        var deviation = (p0 - (2 * p1) + p2).Length();
        var segments = SegmentCount(MathF.Sqrt(deviation / (8f * _tolerance)));

        for (var i = 1; i <= segments; i++)
        {
            var t = (float)i / segments;
            var u = 1 - t;
            Append((u * u * p0) + (2 * u * t * p1) + (t * t * p2));
        }

        return this;
    }

    /// <summary>
    /// 从当前点画三次贝塞尔曲线。
    /// </summary>
    /// <param name="control1">第一个控制点。</param>
    /// <param name="control2">第二个控制点。</param>
    /// <param name="end">终点。</param>
    public PathBuilder CubicBezierTo(PointF control1, PointF control2, PointF end)
    {
        var p0 = RequireCurrentPoint();
        var p1 = ToVector(control1);
        var p2 = ToVector(control2);
        var p3 = ToVector(end);

        // Wang 公式：n = sqrt(3/4 · max(|p0 - 2p1 + p2|, |p1 - 2p2 + p3|) / 容差)。
        var deviation = MathF.Max((p0 - (2 * p1) + p2).Length(), (p1 - (2 * p2) + p3).Length());
        var segments = SegmentCount(MathF.Sqrt(0.75f * deviation / _tolerance));

        for (var i = 1; i <= segments; i++)
        {
            var t = (float)i / segments;
            var u = 1 - t;
            Append((u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3));
        }

        return this;
    }

    /// <summary>
    /// 加一段直线：起点不在当前点上时先连过去（没有当前折线时从起点开始）。
    /// </summary>
    public PathBuilder AddLine(PointF start, PointF end)
    {
        ConnectTo(ToVector(start));
        Append(ToVector(end));
        return this;
    }

    /// <summary>
    /// 加一段椭圆弧：起点不在当前点上时先用直线连过去（没有当前折线时从弧的起点开始）。
    /// </summary>
    /// <param name="center">椭圆中心。</param>
    /// <param name="radiusX">x 方向半径。</param>
    /// <param name="radiusY">y 方向半径。</param>
    /// <param name="rotationDegrees">椭圆自身的旋转角度。</param>
    /// <param name="startAngleDegrees">起始角度。</param>
    /// <param name="sweepAngleDegrees">扫过的角度；负数为逆时针。</param>
    public PathBuilder AddArc(PointF center, float radiusX, float radiusY, float rotationDegrees, float startAngleDegrees, float sweepAngleDegrees)
    {
        EnsureFinite(radiusX, nameof(radiusX));
        EnsureFinite(radiusY, nameof(radiusY));
        EnsureFinite(rotationDegrees, nameof(rotationDegrees));
        EnsureFinite(startAngleDegrees, nameof(startAngleDegrees));
        EnsureFinite(sweepAngleDegrees, nameof(sweepAngleDegrees));

        var points = ArcPoints(ToVector(center), MathF.Abs(radiusX), MathF.Abs(radiusY), rotationDegrees, startAngleDegrees, sweepAngleDegrees);

        ConnectTo(points[0]);
        for (var i = 1; i < points.Length; i++)
        {
            Append(points[i]);
        }

        return this;
    }

    /// <summary>
    /// 加一个完整的椭圆（独立的闭合折线）。
    /// </summary>
    /// <param name="center">中心。</param>
    /// <param name="radiusX">x 方向半径。</param>
    /// <param name="radiusY">y 方向半径。</param>
    public PathBuilder AddEllipse(PointF center, float radiusX, float radiusY)
    {
        EnsureFinite(radiusX, nameof(radiusX));
        EnsureFinite(radiusY, nameof(radiusY));

        FinishCurrent(closed: false);

        var points = ArcPoints(ToVector(center), MathF.Abs(radiusX), MathF.Abs(radiusY), 0f, 0f, 360f);

        // 最后一个点与第一个点重合，闭合折线不需要它。
        _current = [.. points.AsSpan(0, points.Length - 1)];
        FinishCurrent(closed: true);
        return this;
    }

    /// <summary>
    /// 加一个矩形（独立的闭合折线，顺时针）。
    /// </summary>
    public PathBuilder AddRectangle(RectangleF rectangle)
    {
        FinishCurrent(closed: false);

        _current =
        [
            new Vector2(rectangle.Left, rectangle.Top),
            new Vector2(rectangle.Right, rectangle.Top),
            new Vector2(rectangle.Right, rectangle.Bottom),
            new Vector2(rectangle.Left, rectangle.Bottom)
        ];
        FinishCurrent(closed: true);
        return this;
    }

    /// <summary>
    /// 闭合当前折线；之后的第一笔开始新的一段。
    /// </summary>
    public PathBuilder CloseFigure()
    {
        FinishCurrent(closed: true);
        return this;
    }

    /// <summary>
    /// 取到目前为止的路径（当前折线按未闭合收下）。构建器之后还可以继续用。
    /// </summary>
    public VectorPath Build()
    {
        FinishCurrent(closed: false);
        return new VectorPath([.. _figures]);
    }

    private Vector2 RequireCurrentPoint()
    {
        if (_current is null)
        {
            throw new InvalidOperationException("A curve needs a current point; call MoveTo first.");
        }

        return _current[^1];
    }

    private void ConnectTo(Vector2 point)
    {
        if (_current is null)
        {
            _current = [point];
        }
        else
        {
            Append(point);
        }
    }

    /// <summary>追加一个顶点；与上一个顶点重合的跳过（零长度的边对填充与描边都没有意义）。</summary>
    private void Append(Vector2 point)
    {
        if (_current![^1] != point)
        {
            _current.Add(point);
        }
    }

    private void FinishCurrent(bool closed)
    {
        if (_current is { Count: >= 2 })
        {
            // 闭合折线的最后一个顶点若与起点重合，去掉它：闭合边本身已经连回起点。
            if (closed && _current.Count > 2 && _current[^1] == _current[0])
            {
                _current.RemoveAt(_current.Count - 1);
            }

            _figures.Add(new PathFigure([.. _current], closed));
        }

        _current = null;
    }

    private Vector2[] ArcPoints(Vector2 center, float radiusX, float radiusY, float rotationDegrees, float startAngleDegrees, float sweepAngleDegrees)
    {
        var sweep = DegreesToRadians(sweepAngleDegrees);
        var start = DegreesToRadians(startAngleDegrees);
        var radius = MathF.Max(radiusX, radiusY);

        // 弦高误差 r(1 - cos(θ/2)) ≤ 容差 ⇒ 每段最多扫过 2·acos(1 - 容差/r)。
        var maxStep = radius > _tolerance ? 2f * MathF.Acos(1f - (_tolerance / radius)) : MathF.PI / 2f;
        var segments = SegmentCount(MathF.Abs(sweep) / maxStep);

        var rotation = Matrix3x2.CreateRotation(DegreesToRadians(rotationDegrees));
        var points = new Vector2[segments + 1];
        for (var i = 0; i <= segments; i++)
        {
            var angle = start + (sweep * i / segments);
            var onEllipse = new Vector2(radiusX * MathF.Cos(angle), radiusY * MathF.Sin(angle));
            points[i] = center + Vector2.Transform(onEllipse, rotation);
        }

        return points;
    }

    private static int SegmentCount(float estimate)
    {
        if (float.IsNaN(estimate) || estimate < 1f)
        {
            return 1;
        }

        return estimate >= MaxSegmentsPerCurve ? MaxSegmentsPerCurve : (int)MathF.Ceiling(estimate);
    }

    private static float DegreesToRadians(float degrees) => degrees * (MathF.PI / 180f);

    private static Vector2 ToVector(PointF point)
    {
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
        {
            throw new ArgumentException($"Path coordinates must be finite numbers; got ({point.X}, {point.Y}).", nameof(point));
        }

        return new Vector2(point.X, point.Y);
    }

    private static void EnsureFinite(float value, string name)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentException($"{name} must be a finite number; got {value}.", name);
        }
    }
}
