namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 回溯距离码前 120 个值对应的近邻偏移（RFC 9649 第 3.6.2.2.1 节 Figure 20），解码与编码共用。
/// </summary>
internal static class Vp8LDistanceMap
{
    /// <summary>特殊距离码的个数：大于它的距离码表示 <c>码 - 120</c> 个像素。</summary>
    public const int SpecialCodeCount = 120;

    /// <summary>距离码 1..120 的 (xi, yi)，按 xi、yi 交替存放；距离 = xi + yi × 宽度。</summary>
    private static ReadOnlySpan<sbyte> Offsets =>
    [
        0, 1, 1, 0, 1, 1, -1, 1, 0, 2, 2, 0, 1, 2,
        -1, 2, 2, 1, -2, 1, 2, 2, -2, 2, 0, 3, 3, 0,
        1, 3, -1, 3, 3, 1, -3, 1, 2, 3, -2, 3, 3, 2,
        -3, 2, 0, 4, 4, 0, 1, 4, -1, 4, 4, 1, -4, 1,
        3, 3, -3, 3, 2, 4, -2, 4, 4, 2, -4, 2, 0, 5,
        3, 4, -3, 4, 4, 3, -4, 3, 5, 0, 1, 5, -1, 5,
        5, 1, -5, 1, 2, 5, -2, 5, 5, 2, -5, 2, 4, 4,
        -4, 4, 3, 5, -3, 5, 5, 3, -5, 3, 0, 6, 6, 0,
        1, 6, -1, 6, 6, 1, -6, 1, 2, 6, -2, 6, 6, 2,
        -6, 2, 4, 5, -4, 5, 5, 4, -5, 4, 3, 6, -3, 6,
        6, 3, -6, 3, 0, 7, 7, 0, 1, 7, -1, 7, 5, 5,
        -5, 5, 7, 1, -7, 1, 4, 6, -4, 6, 6, 4, -6, 4,
        2, 7, -2, 7, 7, 2, -7, 2, 3, 7, -3, 7, 7, 3,
        -7, 3, 5, 6, -5, 6, 6, 5, -6, 5, 8, 0, 4, 7,
        -4, 7, 7, 4, -7, 4, 8, 1, 8, 2, 6, 6, -6, 6,
        8, 3, 5, 7, -5, 7, 7, 5, -7, 5, 8, 4, 6, 7,
        -6, 7, 7, 6, -7, 6, 8, 5, 7, 7, -7, 7, 8, 6,
        8, 7,
    ];

    /// <summary>
    /// 距离码 → 扫描顺序上的像素距离（至少 1）。
    /// </summary>
    /// <param name="distanceCode">距离码，1 起。</param>
    /// <param name="width">当前图像（或子图）的宽度。</param>
    public static int ToDistance(int distanceCode, int width)
    {
        if (distanceCode > SpecialCodeCount)
        {
            return distanceCode - SpecialCodeCount;
        }

        var index = (distanceCode - 1) * 2;
        var distance = Offsets[index] + (Offsets[index + 1] * width);
        return distance < 1 ? 1 : distance;
    }

    /// <summary>
    /// 像素距离 → 距离码：能用近邻偏移表示的取对应的特殊码，否则 <c>距离 + 120</c>。
    /// </summary>
    /// <param name="distance">扫描顺序上的像素距离，至少 1。</param>
    /// <param name="width">图像宽度。</param>
    public static int ToCode(int distance, int width)
    {
        var yOffset = distance / width;
        var xOffset = distance - (yOffset * width);

        // 两种写法：同一行偏左 xOffset，或者上一行偏右 (width - xOffset)
        var code = FindCode(xOffset, yOffset);
        if (code == 0 && xOffset > 0)
        {
            code = FindCode(xOffset - width, yOffset + 1);
        }

        return code != 0 ? code : distance + SpecialCodeCount;
    }

    private static int FindCode(int xi, int yi)
    {
        if (yi > 7 || xi > 8 || xi < -8)
        {
            return 0;
        }

        for (var i = 0; i < SpecialCodeCount; i++)
        {
            if (Offsets[i * 2] == xi && Offsets[(i * 2) + 1] == yi)
            {
                return i + 1;
            }
        }

        return 0;
    }
}
