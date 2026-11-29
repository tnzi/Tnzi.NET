namespace Tnzi.Imaging.Tests;

/// <summary>
/// 绘制测试的断言：「这些像素是这个颜色，其余一个都没动」。
/// </summary>
internal static class CanvasAssert
{
    /// <summary>
    /// <paramref name="region"/> 以内的像素都等于 <paramref name="inside"/>，以外的与 <paramref name="original"/> 相同。
    /// </summary>
    public static void ExactlyFilled(RasterImage image, Rectangle region, Rgba32 inside, RasterImage original)
    {
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var expected = region.Contains(x, y) ? inside : original[x, y];
                if (image[x, y] != expected)
                {
                    throw new Xunit.Sdk.XunitException($"Pixel ({x}, {y}) is {image[x, y]} but should be {expected}.");
                }
            }
        }
    }

    /// <summary>每个像素 alpha / 255 之和：在全透明的图上用不透明色填充后，就是形状的总覆盖面积。</summary>
    public static double TotalCoverage(RasterImage image)
    {
        double sum = 0;
        foreach (var pixel in image.GetPixelSpan())
        {
            sum += pixel.A / 255d;
        }

        return sum;
    }

    /// <summary>多边形的面积（鞋带公式，取绝对值）。</summary>
    public static double PolygonArea(ReadOnlySpan<Vector2> points)
    {
        double twice = 0;
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            twice += ((double)a.X * b.Y) - ((double)b.X * a.Y);
        }

        return Math.Abs(twice) / 2;
    }
}
