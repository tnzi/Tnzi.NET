namespace Tnzi.Imaging.Tests;

/// <summary>
/// 模拟纸质回路的劣化（测试专用）：任意角度旋转、面积平均缩小、二值化。
/// </summary>
/// <remarks>
/// 这些操作框架本身不需要，只有读码测试要用它们把一张干净的码变成「扫描或拍照回来的样子」，
/// 所以写在测试里而不是进引擎。输入输出都是灰度图（R = G = B，不透明）。
/// </remarks>
internal static class PaperChain
{
    /// <summary>
    /// 绕中心旋转，画布扩大到能装下整幅图，转出来的空角填白（不这么做边角会凭空多出一圈墨）。双线性取样。
    /// </summary>
    public static RasterImage Rotate(RasterImage source, float degrees)
    {
        var radians = degrees * MathF.PI / 180f;
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);

        var width = (int)MathF.Ceiling((MathF.Abs(source.Width * cos) + MathF.Abs(source.Height * sin)) - 0.001f);
        var height = (int)MathF.Ceiling((MathF.Abs(source.Width * sin) + MathF.Abs(source.Height * cos)) - 0.001f);

        var result = new RasterImage(width, height, Rgba32.White);
        var sourceCenter = new Vector2(source.Width / 2f, source.Height / 2f);
        var targetCenter = new Vector2(width / 2f, height / 2f);

        for (var y = 0; y < height; y++)
        {
            var row = result.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                // 目标像素中心反向旋转回源图坐标
                var d = new Vector2(x + 0.5f, y + 0.5f) - targetCenter;
                var sx = (cos * d.X) + (sin * d.Y) + sourceCenter.X - 0.5f;
                var sy = (-sin * d.X) + (cos * d.Y) + sourceCenter.Y - 0.5f;

                row[x] = Gray(Bilinear(source, sx, sy));
            }
        }

        return result;
    }

    /// <summary>面积平均缩小（每个输出像素取它覆盖的源区域的加权平均）。</summary>
    public static RasterImage BoxResize(RasterImage source, int width, int height)
    {
        var result = new RasterImage(width, height);
        var scaleX = (double)source.Width / width;
        var scaleY = (double)source.Height / height;

        for (var y = 0; y < height; y++)
        {
            var row = result.GetRowSpan(y);
            var y0 = y * scaleY;
            var y1 = y0 + scaleY;

            for (var x = 0; x < width; x++)
            {
                var x0 = x * scaleX;
                var x1 = x0 + scaleX;
                double sum = 0, area = 0;

                for (var sy = (int)y0; sy < Math.Min(source.Height, (int)Math.Ceiling(y1)); sy++)
                {
                    var wy = Math.Min(y1, sy + 1) - Math.Max(y0, sy);
                    var sourceRow = source.GetRowSpan(sy);
                    for (var sx = (int)x0; sx < Math.Min(source.Width, (int)Math.Ceiling(x1)); sx++)
                    {
                        var w = wy * (Math.Min(x1, sx + 1) - Math.Max(x0, sx));
                        sum += sourceRow[sx].R * w;
                        area += w;
                    }
                }

                row[x] = Gray(area > 0 ? sum / area : 255);
            }
        }

        return result;
    }

    /// <summary>按阈值二值化（亮度 ≥ 阈值 × 255 为白）。</summary>
    public static RasterImage Threshold(RasterImage source, float threshold)
    {
        var result = source.Clone();
        var cut = threshold * 255f;
        var pixels = result.GetPixelSpan();
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = pixels[i].R >= cut ? Rgba32.White : Rgba32.Black;
        }

        return result;
    }

    private static double Bilinear(RasterImage source, float x, float y)
    {
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        double At(int px, int py) => px < 0 || py < 0 || px >= source.Width || py >= source.Height ? 255 : source[px, py].R;

        var top = (At(x0, y0) * (1 - fx)) + (At(x0 + 1, y0) * fx);
        var bottom = (At(x0, y0 + 1) * (1 - fx)) + (At(x0 + 1, y0 + 1) * fx);
        return (top * (1 - fy)) + (bottom * fy);
    }

    private static Rgba32 Gray(double value)
    {
        var v = (byte)Math.Clamp(Math.Round(value), 0, 255);
        return new Rgba32(v, v, v);
    }
}
