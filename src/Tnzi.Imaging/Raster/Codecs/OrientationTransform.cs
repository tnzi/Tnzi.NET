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
    /// 把按存储方向排列的像素转成显示方向。
    /// </summary>
    /// <param name="image">按存储方向解出的图，归调用方（解码器）所有：不交换宽高的方向会就地改写它。</param>
    /// <param name="orientation">Orientation 标记。</param>
    /// <param name="cancellationToken">每行检查一次。</param>
    /// <returns>
    /// 方向为 1（或无效值）以及 2-4（镜像、旋转 180°）时是同一个实例（后者已就地改写）；
    /// 5-8 交换宽高，是一张新图。
    /// </returns>
    /// <remarks>
    /// 5-8 是转置，按行写出的像素在结果里分散到一列上，不能就地完成：转正的那一刻源图与结果同时在内存里，
    /// 峰值约为输出像素缓冲区的两倍。2-4 只在行内或行间交换像素，不分配。
    /// </remarks>
    public static RasterImage Apply(RasterImage image, int orientation, CancellationToken cancellationToken)
    {
        Check.NotNull(image);

        switch (orientation)
        {
            case 2:
                MirrorRows(image, cancellationToken);
                return image;
            case 3:
                SwapRows(image, cancellationToken);
                MirrorRows(image, cancellationToken);
                return image;
            case 4:
                SwapRows(image, cancellationToken);
                return image;
            case >= 5 and <= 8:
                return Transpose(image, orientation, cancellationToken);
            default:
                return image;
        }
    }

    /// <summary>每一行左右翻转。</summary>
    private static void MirrorRows(RasterImage image, CancellationToken cancellationToken)
    {
        for (var y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            image.GetRowSpan(y).Reverse();
        }
    }

    /// <summary>上下翻转：第 y 行与倒数第 y 行交换。</summary>
    private static void SwapRows(RasterImage image, CancellationToken cancellationToken)
    {
        for (int top = 0, bottom = image.Height - 1; top < bottom; top++, bottom--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var upper = image.GetRowSpan(top);
            var lower = image.GetRowSpan(bottom);
            for (var x = 0; x < upper.Length; x++)
            {
                (upper[x], lower[x]) = (lower[x], upper[x]);
            }
        }

        // 只有一行时上面的循环一次也不跑；照样检查一次，取消的语义不随尺寸变化。
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>5-8：交换宽高，写进一张新图。</summary>
    private static RasterImage Transpose(RasterImage image, int orientation, CancellationToken cancellationToken)
    {
        var width = image.Width;
        var height = image.Height;
        var outWidth = height;

        var result = GC.AllocateUninitializedArray<Rgba32>(width * height);
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                var (dx, dy) = Map(orientation, x, y, width, height);
                result[(dy * outWidth) + dx] = row[x];
            }
        }

        return new RasterImage(outWidth, width, result);
    }

    /// <summary>存储坐标 (x, y) 在转置后（方向 5-8）的位置。</summary>
    private static (int X, int Y) Map(int orientation, int x, int y, int width, int height) => orientation switch
    {
        5 => (y, x),
        6 => (height - 1 - y, x),
        7 => (height - 1 - y, width - 1 - x),
        8 => (y, width - 1 - x),
        _ => throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "Only orientations 5-8 transpose the image.")
    };
}
