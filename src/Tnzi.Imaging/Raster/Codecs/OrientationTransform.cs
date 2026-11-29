namespace Tnzi.Imaging.Raster.Codecs;

/// <summary>
/// 按 EXIF / TIFF 的 Orientation 标记（1-8）把像素转正。
/// </summary>
/// <remarks>
/// <para>
/// 标记的含义是「存储的第 0 行、第 0 列在画面里的位置」（TIFF 6.0 第 274 号标签）：
/// </para>
/// <list type="table">
/// <item><term>1</term><description>正常</description></item>
/// <item><term>2</term><description>水平镜像</description></item>
/// <item><term>3</term><description>旋转 180°</description></item>
/// <item><term>4</term><description>垂直镜像</description></item>
/// <item><term>5</term><description>沿主对角线转置</description></item>
/// <item><term>6</term><description>顺时针旋转 90°</description></item>
/// <item><term>7</term><description>沿副对角线转置</description></item>
/// <item><term>8</term><description>逆时针旋转 90°</description></item>
/// </list>
/// <para>5-8 会交换宽高。范围外的值一律按 1 处理（相机与软件写坏的标记并不少见，按「不转」比拒绝整张图更合适）。</para>
/// </remarks>
internal static class OrientationTransform
{
    /// <summary>不需要变换的方向。</summary>
    public const int Normal = 1;

    /// <summary>这个方向是否交换宽高。</summary>
    public static bool SwapsDimensions(int orientation) => orientation is >= 5 and <= 8;

    /// <summary>
    /// 把按存储方向排列的像素转成显示方向；方向为 1（或无效值）时原样返回同一个实例。
    /// </summary>
    /// <param name="image">按存储方向解出的图。</param>
    /// <param name="orientation">Orientation 标记。</param>
    public static RasterImage Apply(RasterImage image, int orientation)
    {
        Check.NotNull(image);

        if (orientation is < 2 or > 8)
        {
            return image;
        }

        var width = image.Width;
        var height = image.Height;
        var swap = SwapsDimensions(orientation);
        var outWidth = swap ? height : width;
        var outHeight = swap ? width : height;

        var source = image.GetPixelSpan();
        var result = new Rgba32[source.Length];

        for (var y = 0; y < height; y++)
        {
            var row = source.Slice(y * width, width);
            for (var x = 0; x < width; x++)
            {
                var (dx, dy) = Map(orientation, x, y, width, height);
                result[(dy * outWidth) + dx] = row[x];
            }
        }

        return new RasterImage(outWidth, outHeight, result);
    }

    /// <summary>存储坐标 (x, y) 在显示方向上的位置。</summary>
    private static (int X, int Y) Map(int orientation, int x, int y, int width, int height) => orientation switch
    {
        2 => (width - 1 - x, y),
        3 => (width - 1 - x, height - 1 - y),
        4 => (x, height - 1 - y),
        5 => (y, x),
        6 => (height - 1 - y, x),
        7 => (height - 1 - y, width - 1 - x),
        8 => (y, width - 1 - x),
        _ => (x, y)
    };
}
