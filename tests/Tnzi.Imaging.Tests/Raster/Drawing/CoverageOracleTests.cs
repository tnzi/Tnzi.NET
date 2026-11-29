namespace Tnzi.Imaging.Tests;

/// <summary>
/// 逐像素覆盖率与精确面积比对：每个像素的 alpha 必须等于「多边形与这个像素方格的交集面积」× 255（差 1 以内）。
/// </summary>
/// <remarks>
/// 精确面积用一个与光栅化器无关的方法算：Sutherland-Hodgman 把多边形裁到像素方格里，再用鞋带公式求面积。
/// 对简单多边形（凸的或凹的）带符号面积都是对的。
/// </remarks>
public class CoverageOracleTests
{
    public static TheoryData<int> Seeds => [1, 2, 3, 4, 5, 6];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RandomSimplePolygons_MatchTheExactPixelAreas(int seed)
    {
        var random = new Random(seed);
        const int size = 90;

        // 围着一个中心按角度排序的随机顶点组成星形多边形：一定是简单多边形，通常是凹的，
        // 部分顶点落在图外（-20..110），高度跨过多条 64 行的带。
        var count = random.Next(3, 12);
        var center = new Vector2(random.Next(20, 70), random.Next(20, 70));
        var points = Enumerable.Range(0, count)
            .Select(i => (Angle: (i + (random.NextDouble() * 0.8)) * 2 * Math.PI / count, Radius: 5 + (random.NextDouble() * 60)))
            .Select(p => center + new Vector2((float)(p.Radius * Math.Cos(p.Angle)), (float)(p.Radius * Math.Sin(p.Angle))))
            .ToArray();
        if (seed % 2 == 0)
        {
            Array.Reverse(points);
        }

        var builder = new PathBuilder().MoveTo(new PointF(points[0].X, points[0].Y));
        foreach (var point in points.Skip(1))
        {
            builder.LineTo(new PointF(point.X, point.Y));
        }

        var image = new RasterImage(size, size);
        new RasterCanvas(image).FillPath(Rgba32.White, builder.CloseFigure().Build());

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var area = PixelArea(points, x, y);
                ((double)image[x, y].A).ShouldBe(area * 255, 1.0, $"pixel ({x}, {y}), exact area {area:F4}");
            }
        }
    }

    private static double PixelArea(Vector2[] polygon, int x, int y)
    {
        IReadOnlyList<(double X, double Y)> clipped = polygon.Select(p => ((double)p.X, (double)p.Y)).ToList();
        clipped = ClipAgainst(clipped, p => p.X >= x, (a, b) => Intersect(a, b, x, vertical: true));
        clipped = ClipAgainst(clipped, p => p.X <= x + 1, (a, b) => Intersect(a, b, x + 1, vertical: true));
        clipped = ClipAgainst(clipped, p => p.Y >= y, (a, b) => Intersect(a, b, y, vertical: false));
        clipped = ClipAgainst(clipped, p => p.Y <= y + 1, (a, b) => Intersect(a, b, y + 1, vertical: false));

        double twice = 0;
        for (var i = 0; i < clipped.Count; i++)
        {
            var a = clipped[i];
            var b = clipped[(i + 1) % clipped.Count];
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        return Math.Abs(twice) / 2;
    }

    private static List<(double X, double Y)> ClipAgainst(
        IReadOnlyList<(double X, double Y)> polygon,
        Func<(double X, double Y), bool> inside,
        Func<(double X, double Y), (double X, double Y), (double X, double Y)> intersect)
    {
        var result = new List<(double X, double Y)>();
        for (var i = 0; i < polygon.Count; i++)
        {
            var current = polygon[i];
            var previous = polygon[(i + polygon.Count - 1) % polygon.Count];
            if (inside(current))
            {
                if (!inside(previous))
                {
                    result.Add(intersect(previous, current));
                }

                result.Add(current);
            }
            else if (inside(previous))
            {
                result.Add(intersect(previous, current));
            }
        }

        return result;
    }

    private static (double X, double Y) Intersect((double X, double Y) a, (double X, double Y) b, double value, bool vertical)
    {
        var t = vertical ? (value - a.X) / (b.X - a.X) : (value - a.Y) / (b.Y - a.Y);
        return (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
    }
}
