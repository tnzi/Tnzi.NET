using System.Runtime.CompilerServices;

namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8 的环路滤波（RFC 6386 第 15 节）：在宏块边缘与 4×4 子块边缘上平滑块效应。
/// </summary>
/// <remarks>
/// <para>
/// 对一个宏块的处理顺序是固定的：左边缘、内部竖边、上边缘、内部横边（RFC 6386 第 15.1 节），
/// 宏块之间按光栅顺序。前面的滤波结果会被后面的读到，所以顺序不同结果就不同。
/// </para>
/// <para>
/// 所有运算的输入都是 0-255 的像素，中间值落在很小的范围内并在写回前裁剪；
/// 下标都在调用方给出的平面之内：宏块边缘只在不是帧的第一行（列）时才滤，
/// 此时边缘两侧各有至少 4 个像素属于已经解出的宏块；内部边缘两侧各有 4 个像素在本宏块里。
/// </para>
/// <para>
/// 每个采样点的 8 个像素（边缘前侧 p3-p0、后侧 q0-q3）读进局部变量一次，判定与调整都在局部变量上做，
/// 只把改动过的像素写回：这是解码里最热的一段循环。
/// </para>
/// </remarks>
internal static class Vp8LoopFilter
{
    /// <summary>宏块边缘的边界阈值比子块边缘高这么多（RFC 6386 第 15.2 节 mbedge_limit = ((level + 2) * 2) + interior）。</summary>
    private const int MacroblockEdgeBonus = 4;

    /// <summary>
    /// 对平面上一个宏块做环路滤波。
    /// </summary>
    /// <param name="simple">简单滤波器（只处理亮度）还是普通滤波器。</param>
    /// <param name="strength">这个宏块的参数；<see cref="Vp8FilterStrength.EdgeLimit"/> 为 0 时不做任何事。</param>
    /// <param name="filterInner">是否滤内部子块边缘（B_PRED 宏块或有非零系数的宏块）。</param>
    /// <param name="planes">三个平面。</param>
    /// <param name="macroblockX">宏块列。</param>
    /// <param name="macroblockY">宏块行。</param>
    public static void FilterMacroblock(bool simple, Vp8FilterStrength strength, bool filterInner, Vp8Planes planes, int macroblockX, int macroblockY)
    {
        if (strength.EdgeLimit == 0)
        {
            return;
        }

        var limit = strength.EdgeLimit;
        var y = planes.Y;
        var yStride = planes.LumaStride;
        var yOffset = (macroblockY * 16 * yStride) + (macroblockX * 16);

        if (simple)
        {
            if (macroblockX > 0)
            {
                SimpleEdge(y, yOffset, 1, yStride, 16, limit + MacroblockEdgeBonus);
            }

            if (filterInner)
            {
                for (var x = 4; x < 16; x += 4)
                {
                    SimpleEdge(y, yOffset + x, 1, yStride, 16, limit);
                }
            }

            if (macroblockY > 0)
            {
                SimpleEdge(y, yOffset, yStride, 1, 16, limit + MacroblockEdgeBonus);
            }

            if (filterInner)
            {
                for (var row = 4; row < 16; row += 4)
                {
                    SimpleEdge(y, yOffset + (row * yStride), yStride, 1, 16, limit);
                }
            }

            return;
        }

        var interior = strength.InteriorLimit;
        var hev = strength.HighEdgeVarianceThreshold;
        var u = planes.U;
        var v = planes.V;
        var uvStride = planes.ChromaStride;
        var uvOffset = (macroblockY * 8 * uvStride) + (macroblockX * 8);

        if (macroblockX > 0)
        {
            MacroblockEdge(y, yOffset, 1, yStride, 16, limit + MacroblockEdgeBonus, interior, hev);
            MacroblockEdge(u, uvOffset, 1, uvStride, 8, limit + MacroblockEdgeBonus, interior, hev);
            MacroblockEdge(v, uvOffset, 1, uvStride, 8, limit + MacroblockEdgeBonus, interior, hev);
        }

        if (filterInner)
        {
            for (var x = 4; x < 16; x += 4)
            {
                SubblockEdge(y, yOffset + x, 1, yStride, 16, limit, interior, hev);
            }

            SubblockEdge(u, uvOffset + 4, 1, uvStride, 8, limit, interior, hev);
            SubblockEdge(v, uvOffset + 4, 1, uvStride, 8, limit, interior, hev);
        }

        if (macroblockY > 0)
        {
            MacroblockEdge(y, yOffset, yStride, 1, 16, limit + MacroblockEdgeBonus, interior, hev);
            MacroblockEdge(u, uvOffset, uvStride, 1, 8, limit + MacroblockEdgeBonus, interior, hev);
            MacroblockEdge(v, uvOffset, uvStride, 1, 8, limit + MacroblockEdgeBonus, interior, hev);
        }

        if (filterInner)
        {
            for (var row = 4; row < 16; row += 4)
            {
                SubblockEdge(y, yOffset + (row * yStride), yStride, 1, 16, limit, interior, hev);
            }

            SubblockEdge(u, uvOffset + (4 * uvStride), uvStride, 1, 8, limit, interior, hev);
            SubblockEdge(v, uvOffset + (4 * uvStride), uvStride, 1, 8, limit, interior, hev);
        }
    }

    /// <summary>
    /// 简单滤波器的一条边（RFC 6386 第 15.2 节）：边缘差足够小时只调整紧挨边缘的两个像素。
    /// </summary>
    /// <param name="pixels">平面。</param>
    /// <param name="offset">边缘上第一个采样点（边缘后侧的第一个像素 q0）。</param>
    /// <param name="across">跨越边缘的步长（竖边为 1，横边为行距）。</param>
    /// <param name="along">沿着边缘的步长。</param>
    /// <param name="count">沿边缘的像素数。</param>
    /// <param name="limit">边界阈值。</param>
    private static void SimpleEdge(byte[] pixels, int offset, int across, int along, int count, int limit)
    {
        for (var n = 0; n < count; n++, offset += along)
        {
            int p1 = pixels[offset - (2 * across)], p0 = pixels[offset - across];
            int q0 = pixels[offset], q1 = pixels[offset + across];
            if (EdgeDifference(p1, p0, q0, q1) <= limit)
            {
                AdjustWithOuterTaps(pixels, offset, across, p1, p0, q0, q1);
            }
        }
    }

    /// <summary>普通滤波器的宏块边缘：高方差时只调整两个像素，否则两侧各调整三个（RFC 6386 第 15.3 节 MBfilter）。</summary>
    private static void MacroblockEdge(byte[] pixels, int offset, int across, int along, int count, int limit, int interior, int hevThreshold)
    {
        for (var n = 0; n < count; n++, offset += along)
        {
            int p1 = pixels[offset - (2 * across)], p0 = pixels[offset - across];
            int q0 = pixels[offset], q1 = pixels[offset + across];
            if (EdgeDifference(p1, p0, q0, q1) > limit)
            {
                continue;
            }

            int p3 = pixels[offset - (4 * across)], p2 = pixels[offset - (3 * across)];
            int q2 = pixels[offset + (2 * across)], q3 = pixels[offset + (3 * across)];
            if (!InteriorIsSmooth(p3, p2, p1, p0, q0, q1, q2, q3, interior))
            {
                continue;
            }

            if (Math.Max(Math.Abs(p1 - p0), Math.Abs(q1 - q0)) > hevThreshold)
            {
                AdjustWithOuterTaps(pixels, offset, across, p1, p0, q0, q1);
                continue;
            }

            // 非高方差：按 27/18/9 的权重分别调整两侧的三个像素
            var w = ClampToSByte(ClampToSByte(p1 - q1) + (3 * (q0 - p0)));
            var a = ((27 * w) + 63) >> 7;
            pixels[offset - across] = ClampToByte(p0 + a);
            pixels[offset] = ClampToByte(q0 - a);
            a = ((18 * w) + 63) >> 7;
            pixels[offset - (2 * across)] = ClampToByte(p1 + a);
            pixels[offset + across] = ClampToByte(q1 - a);
            a = ((9 * w) + 63) >> 7;
            pixels[offset - (3 * across)] = ClampToByte(p2 + a);
            pixels[offset + (2 * across)] = ClampToByte(q2 - a);
        }
    }

    /// <summary>普通滤波器的子块边缘：高方差时只调整两个像素，否则两侧各调整两个（RFC 6386 第 15.3 节 subblock_filter）。</summary>
    private static void SubblockEdge(byte[] pixels, int offset, int across, int along, int count, int limit, int interior, int hevThreshold)
    {
        for (var n = 0; n < count; n++, offset += along)
        {
            int p1 = pixels[offset - (2 * across)], p0 = pixels[offset - across];
            int q0 = pixels[offset], q1 = pixels[offset + across];
            if (EdgeDifference(p1, p0, q0, q1) > limit)
            {
                continue;
            }

            int p3 = pixels[offset - (4 * across)], p2 = pixels[offset - (3 * across)];
            int q2 = pixels[offset + (2 * across)], q3 = pixels[offset + (3 * across)];
            if (!InteriorIsSmooth(p3, p2, p1, p0, q0, q1, q2, q3, interior))
            {
                continue;
            }

            if (Math.Max(Math.Abs(p1 - p0), Math.Abs(q1 - q0)) > hevThreshold)
            {
                AdjustWithOuterTaps(pixels, offset, across, p1, p0, q0, q1);
                continue;
            }

            // 非高方差：common_adjust 不带外侧抽头，外侧两个像素再按一半的调整量移动
            var a = ClampToSByte(3 * (q0 - p0));
            var forQ = ClampToSByte(a + 4) >> 3;
            var forP = ClampToSByte(a + 3) >> 3;
            var outer = (forQ + 1) >> 1;
            pixels[offset - (2 * across)] = ClampToByte(p1 + outer);
            pixels[offset - across] = ClampToByte(p0 + forP);
            pixels[offset] = ClampToByte(q0 - forQ);
            pixels[offset + across] = ClampToByte(q1 - outer);
        }
    }

    /// <summary>
    /// 规范的边缘差 2·|p0 - q0| + ⌊|p1 - q1| / 2⌋（RFC 6386 第 15.2 节），调用方拿它直接与边界阈值比较。
    /// libwebp 写成 4·|p0 - q0| + |p1 - q1| ≤ 2·limit + 1，两者对所有整数输入等价。
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int EdgeDifference(int p1, int p0, int q0, int q1) => (Math.Abs(p0 - q0) * 2) + (Math.Abs(p1 - q1) >> 1);

    /// <summary>边缘两侧各自的相邻差都不超过内部阈值（RFC 6386 第 15.3 节 filter_yes）。</summary>
    /// <remarks>先取六个差的最大值再比较一次：这些判定在真实图像上几乎随机，逐个短路会造成大量分支预测失败。</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool InteriorIsSmooth(int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3, int interior)
    {
        var before = Math.Max(Math.Max(Math.Abs(p3 - p2), Math.Abs(p2 - p1)), Math.Abs(p1 - p0));
        var after = Math.Max(Math.Max(Math.Abs(q3 - q2), Math.Abs(q2 - q1)), Math.Abs(q1 - q0));
        return Math.Max(before, after) <= interior;
    }

    /// <summary>
    /// 规范的 common_adjust（带外侧抽头）：按 3·(q0 - p0) + (p1 - q1) 调整 p0 与 q0，其余像素不动。
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AdjustWithOuterTaps(byte[] pixels, int offset, int across, int p1, int p0, int q0, int q1)
    {
        var a = ClampToSByte(ClampToSByte(p1 - q1) + (3 * (q0 - p0)));
        var forQ = ClampToSByte(a + 4) >> 3;
        var forP = ClampToSByte(a + 3) >> 3;
        pixels[offset] = ClampToByte(q0 - forQ);
        pixels[offset - across] = ClampToByte(p0 + forP);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClampToSByte(int value) => value < sbyte.MinValue ? sbyte.MinValue : value > sbyte.MaxValue ? sbyte.MaxValue : value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ClampToByte(int value) => (uint)value <= byte.MaxValue ? (byte)value : value < 0 ? (byte)0 : byte.MaxValue;
}
