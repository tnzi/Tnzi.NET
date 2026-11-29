namespace Tnzi.Imaging.Tests;

/// <summary>
/// 路径构建：连线规则、曲线展平精度与段数上界。
/// </summary>
public class PathBuilderTests
{
    [Fact]
    public void AddLine_ConnectsFromTheCurrentPoint()
    {
        var path = new PathBuilder()
            .AddLine(new PointF(0, 0), new PointF(10, 0))
            .AddLine(new PointF(10, 5), new PointF(0, 5))
            .CloseFigure()
            .Build();

        path.Figures.Count.ShouldBe(1);
        path.Figures[0].IsClosed.ShouldBeTrue();
        path.Figures[0].Points.ToArray().ShouldBe([new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 5), new Vector2(0, 5)]);
        path.Bounds.ShouldBe(RectangleF.FromLTRB(0, 0, 10, 5));
    }

    [Fact]
    public void Ellipse_StaysWithinTheToleranceOfTheTrueCircle()
    {
        const float radius = 50f;
        const float tolerance = 0.25f;
        var path = new PathBuilder(tolerance).AddEllipse(new PointF(100, 100), radius, radius).Build();

        var points = path.Figures[0].Points.ToArray();
        points.Length.ShouldBeGreaterThan(8);
        path.Figures[0].IsClosed.ShouldBeTrue();

        // 顶点在圆上，相邻两点连线的中点（弦的最远处）离圆不超过容差。
        for (var i = 0; i < points.Length; i++)
        {
            Vector2.Distance(points[i], new Vector2(100, 100)).ShouldBe(radius, 0.01f);
            var mid = (points[i] + points[(i + 1) % points.Length]) / 2;
            (radius - Vector2.Distance(mid, new Vector2(100, 100))).ShouldBeLessThanOrEqualTo(tolerance + 0.001f);
        }
    }

    [Fact]
    public void Arc_UsesScreenCoordinates_PositiveSweepTurnsTowardsPositiveY()
    {
        var path = new PathBuilder().AddArc(new PointF(0, 0), 10, 10, 0, 0, 90).Build();
        var points = path.Figures[0].Points.ToArray();

        points[0].X.ShouldBe(10f, 0.001f);
        points[0].Y.ShouldBe(0f, 0.001f);
        points[^1].X.ShouldBe(0f, 0.001f);
        points[^1].Y.ShouldBe(10f, 0.001f);
    }

    [Fact]
    public void QuadraticBezier_PassesThroughItsMidpoint()
    {
        var path = new PathBuilder(0.01f)
            .MoveTo(new PointF(0, 0))
            .QuadraticBezierTo(new PointF(50, 100), new PointF(100, 0))
            .Build();

        // t = 0.5 时曲线在 (50, 50)；展平后的折线必然经过离它不到容差的地方。
        var closest = path.Figures[0].Points.ToArray().Min(p => Vector2.Distance(p, new Vector2(50, 50)));
        closest.ShouldBeLessThan(1f);
    }

    [Fact]
    public void HugeCurve_IsCappedInSegments()
    {
        var path = new PathBuilder().AddEllipse(new PointF(0, 0), 1e9f, 1e9f).Build();
        path.Figures[0].Points.Length.ShouldBeLessThanOrEqualTo(4096);
    }

    [Fact]
    public void NonFiniteCoordinates_AreRejected()
    {
        Should.Throw<ArgumentException>(() => new PathBuilder().MoveTo(new PointF(float.NaN, 0)));
        Should.Throw<ArgumentException>(() => new PathBuilder().AddEllipse(new PointF(0, 0), float.PositiveInfinity, 1));
    }

    [Fact]
    public void CurveWithoutACurrentPoint_Throws()
    {
        Should.Throw<InvalidOperationException>(() => new PathBuilder().QuadraticBezierTo(new PointF(1, 1), new PointF(2, 2)));
    }

    [Fact]
    public void Transform_And_Translate_ReturnNewPaths()
    {
        var path = new PathBuilder().AddRectangle(new RectangleF(0, 0, 10, 10)).Build();
        var moved = path.Translate(5, 7);

        moved.Bounds.ShouldBe(new RectangleF(5, 7, 10, 10));
        path.Bounds.ShouldBe(new RectangleF(0, 0, 10, 10));
    }
}
