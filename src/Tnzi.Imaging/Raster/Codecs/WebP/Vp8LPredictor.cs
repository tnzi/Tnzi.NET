namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 预测变换的 14 种预测模式（RFC 9649 第 3.5.1 节 Table 2），解码的逆变换与编码器的正变换共用同一份实现，
/// 保证两边对同一组邻居算出同一个预测值。
/// </summary>
internal static class Vp8LPredictor
{
    /// <summary>预测模式的个数。</summary>
    public const int ModeCount = 14;

    /// <summary>
    /// 一个像素的预测值（按规范的边界规则：左上角为不透明黑，首行取左邻，首列取上邻）。
    /// </summary>
    /// <param name="mode">模式 0..15；14、15 规范未定义，按模式 0 处理（与 libwebp 的「填充哨兵」一致）。</param>
    /// <param name="pixels">已经重建好的像素（当前像素之前的全部像素都必须是最终值）。</param>
    /// <param name="index">当前像素的下标。</param>
    /// <param name="x">当前像素的列。</param>
    /// <param name="width">图像宽度。</param>
    public static uint Predict(int mode, ReadOnlySpan<uint> pixels, int index, int x, int width)
    {
        if (index < width)
        {
            return index == 0 ? Vp8LPixel.OpaqueBlack : pixels[index - 1];
        }

        if (x == 0)
        {
            return pixels[index - width];
        }

        // 最右一列的右上邻按规范取「当前行最左的像素」，在线性下标上恰好就是 index - width + 1
        var left = pixels[index - 1];
        var top = pixels[index - width];
        var topLeft = pixels[index - width - 1];
        var topRight = pixels[index - width + 1];

        return mode switch
        {
            1 => left,
            2 => top,
            3 => topRight,
            4 => topLeft,
            5 => Average2(Average2(left, topRight), top),
            6 => Average2(left, topLeft),
            7 => Average2(left, top),
            8 => Average2(topLeft, top),
            9 => Average2(top, topRight),
            10 => Average2(Average2(left, topLeft), Average2(top, topRight)),
            11 => Select(left, top, topLeft),
            12 => ClampAddSubtractFull(left, top, topLeft),
            13 => ClampAddSubtractHalf(Average2(left, top), topLeft),
            _ => Vp8LPixel.OpaqueBlack,
        };
    }

    /// <summary>逐通道向下取整的平均。</summary>
    private static uint Average2(uint a, uint b) => (((a ^ b) & 0xFEFEFEFEu) >> 1) + (a & b);

    private static uint Select(uint left, uint top, uint topLeft)
    {
        // 估计值 = L + T - TL；离估计值更近（曼哈顿距离）的那个邻居胜出
        var distanceToLeft = 0;
        var distanceToTop = 0;
        for (var shift = 0; shift < 32; shift += 8)
        {
            var l = (int)((left >> shift) & 0xFF);
            var t = (int)((top >> shift) & 0xFF);
            var tl = (int)((topLeft >> shift) & 0xFF);
            var estimate = l + t - tl;
            distanceToLeft += Math.Abs(estimate - l);
            distanceToTop += Math.Abs(estimate - t);
        }

        return distanceToLeft < distanceToTop ? left : top;
    }

    private static uint ClampAddSubtractFull(uint a, uint b, uint c)
    {
        uint result = 0;
        for (var shift = 0; shift < 32; shift += 8)
        {
            var value = (int)((a >> shift) & 0xFF) + (int)((b >> shift) & 0xFF) - (int)((c >> shift) & 0xFF);
            result |= (uint)Math.Clamp(value, 0, 255) << shift;
        }

        return result;
    }

    private static uint ClampAddSubtractHalf(uint a, uint b)
    {
        uint result = 0;
        for (var shift = 0; shift < 32; shift += 8)
        {
            var ca = (int)((a >> shift) & 0xFF);
            var cb = (int)((b >> shift) & 0xFF);
            result |= (uint)Math.Clamp(ca + ((ca - cb) / 2), 0, 255) << shift;
        }

        return result;
    }
}
