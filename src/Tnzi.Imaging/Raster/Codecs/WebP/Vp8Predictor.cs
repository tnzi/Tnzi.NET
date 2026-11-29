namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8 的帧内预测（RFC 6386 第 12 节）：16×16 亮度、8×8 色度与 4×4 亮度子块。
/// </summary>
/// <remarks>
/// <para>
/// 所有函数都在一块带边框的工作区上运算：<c>offset</c> 是块左上角，<c>offset - stride</c> 起是上方一行
/// （子块还要往右多读 4 个「右上方」像素），<c>offset - 1</c> 起是左侧一列，<c>offset - stride - 1</c> 是左上角。
/// 帧边缘之外的边框由调用方填好（上方 127、左侧 129，见 <see cref="Vp8FrameDecoder"/>），
/// 所以除了 16×16 与色度的 DC 模式需要知道「哪一侧不存在」之外，这里不必关心块在帧里的位置。
/// </para>
/// <para>预测只读工作区里已经确定的像素、只写块本身，下标全部落在调用方分配的工作区之内。</para>
/// </remarks>
internal static class Vp8Predictor
{
    /// <summary>两侧都不存在时 DC 预测取的值（RFC 6386 第 12.2 节）。</summary>
    private const byte MidGray = 128;

    /// <summary>
    /// 16×16 亮度或 8×8 色度块的预测。
    /// </summary>
    /// <param name="mode">模式。</param>
    /// <param name="size">16 或 8。</param>
    /// <param name="pixels">工作区。</param>
    /// <param name="offset">块左上角。</param>
    /// <param name="stride">行距。</param>
    /// <param name="hasAbove">上方是否有宏块（不在帧的第一行）。</param>
    /// <param name="hasLeft">左侧是否有宏块（不在帧的第一列）。</param>
    public static void PredictBlock(Vp8MacroblockMode mode, int size, Span<byte> pixels, int offset, int stride, bool hasAbove, bool hasLeft)
    {
        switch (mode)
        {
            case Vp8MacroblockMode.Vertical:
                {
                    var above = pixels.Slice(offset - stride, size);
                    for (var y = 0; y < size; y++)
                    {
                        above.CopyTo(pixels.Slice(offset + (y * stride), size));
                    }

                    break;
                }

            case Vp8MacroblockMode.Horizontal:
                for (var y = 0; y < size; y++)
                {
                    var row = offset + (y * stride);
                    pixels.Slice(row, size).Fill(pixels[row - 1]);
                }

                break;

            case Vp8MacroblockMode.TrueMotion:
                TrueMotion(size, pixels, offset, stride);
                break;

            default:
                Fill(size, pixels, offset, stride, DcValue(size, pixels, offset, stride, hasAbove, hasLeft));
                break;
        }
    }

    /// <summary>
    /// 4×4 亮度子块的预测（RFC 6386 第 12.3 节）。
    /// </summary>
    /// <param name="mode">模式。</param>
    /// <param name="pixels">工作区；上方一行要有 8 个有效像素（含右上方 4 个）。</param>
    /// <param name="offset">子块左上角。</param>
    /// <param name="stride">行距。</param>
    public static void PredictSubblock(Vp8SubblockMode mode, Span<byte> pixels, int offset, int stride)
    {
        // 规范的记号：A-H 是上方一行（E-H 在右上方），I-L 是左侧一列，X 是左上角
        var top = offset - stride;
        int x0 = pixels[top - 1];
        int a = pixels[top], b = pixels[top + 1], c = pixels[top + 2], d = pixels[top + 3];
        int e = pixels[top + 4], f = pixels[top + 5], g = pixels[top + 6], h = pixels[top + 7];
        int i = pixels[offset - 1], j = pixels[offset + stride - 1], k = pixels[offset + (2 * stride) - 1], l = pixels[offset + (3 * stride) - 1];

        switch (mode)
        {
            case Vp8SubblockMode.TrueMotion:
                TrueMotion(4, pixels, offset, stride);
                break;

            case Vp8SubblockMode.Vertical:
                {
                    var p0 = Average3(x0, a, b);
                    var p1 = Average3(a, b, c);
                    var p2 = Average3(b, c, d);
                    var p3 = Average3(c, d, e);
                    for (var y = 0; y < 4; y++)
                    {
                        SetRow(pixels, offset + (y * stride), p0, p1, p2, p3);
                    }

                    break;
                }

            case Vp8SubblockMode.Horizontal:
                pixels.Slice(offset, 4).Fill(Average3(x0, i, j));
                pixels.Slice(offset + stride, 4).Fill(Average3(i, j, k));
                pixels.Slice(offset + (2 * stride), 4).Fill(Average3(j, k, l));
                pixels.Slice(offset + (3 * stride), 4).Fill(Average3(k, l, l));
                break;

            case Vp8SubblockMode.DownLeft:
                {
                    var ab = Average3(a, b, c);
                    var bc = Average3(b, c, d);
                    var cd = Average3(c, d, e);
                    var de = Average3(d, e, f);
                    var ef = Average3(e, f, g);
                    var fg = Average3(f, g, h);
                    var gh = Average3(g, h, h);
                    SetRow(pixels, offset, ab, bc, cd, de);
                    SetRow(pixels, offset + stride, bc, cd, de, ef);
                    SetRow(pixels, offset + (2 * stride), cd, de, ef, fg);
                    SetRow(pixels, offset + (3 * stride), de, ef, fg, gh);
                    break;
                }

            case Vp8SubblockMode.DownRight:
                {
                    var lk = Average3(j, k, l);
                    var kj = Average3(i, j, k);
                    var ji = Average3(x0, i, j);
                    var ix = Average3(a, x0, i);
                    var xa = Average3(b, a, x0);
                    var ab = Average3(c, b, a);
                    var bc = Average3(d, c, b);
                    SetRow(pixels, offset, ix, xa, ab, bc);
                    SetRow(pixels, offset + stride, ji, ix, xa, ab);
                    SetRow(pixels, offset + (2 * stride), kj, ji, ix, xa);
                    SetRow(pixels, offset + (3 * stride), lk, kj, ji, ix);
                    break;
                }

            case Vp8SubblockMode.VerticalRight:
                {
                    var xa2 = Average2(x0, a);
                    var ab2 = Average2(a, b);
                    var bc2 = Average2(b, c);
                    var cd2 = Average2(c, d);
                    var kji = Average3(k, j, i);
                    var jix = Average3(j, i, x0);
                    var ixa = Average3(i, x0, a);
                    var xab = Average3(x0, a, b);
                    var abc = Average3(a, b, c);
                    var bcd = Average3(b, c, d);
                    SetRow(pixels, offset, xa2, ab2, bc2, cd2);
                    SetRow(pixels, offset + stride, ixa, xab, abc, bcd);
                    SetRow(pixels, offset + (2 * stride), jix, xa2, ab2, bc2);
                    SetRow(pixels, offset + (3 * stride), kji, ixa, xab, abc);
                    break;
                }

            case Vp8SubblockMode.VerticalLeft:
                {
                    var ab2 = Average2(a, b);
                    var bc2 = Average2(b, c);
                    var cd2 = Average2(c, d);
                    var de2 = Average2(d, e);
                    var abc = Average3(a, b, c);
                    var bcd = Average3(b, c, d);
                    var cde = Average3(c, d, e);
                    var def = Average3(d, e, f);
                    var efg = Average3(e, f, g);
                    var fgh = Average3(f, g, h);
                    SetRow(pixels, offset, ab2, bc2, cd2, de2);
                    SetRow(pixels, offset + stride, abc, bcd, cde, def);
                    SetRow(pixels, offset + (2 * stride), bc2, cd2, de2, efg);
                    SetRow(pixels, offset + (3 * stride), bcd, cde, def, fgh);
                    break;
                }

            case Vp8SubblockMode.HorizontalDown:
                {
                    var ix2 = Average2(i, x0);
                    var ji2 = Average2(j, i);
                    var kj2 = Average2(k, j);
                    var lk2 = Average2(l, k);
                    var abc = Average3(a, b, c);
                    var xab = Average3(x0, a, b);
                    var ixa = Average3(i, x0, a);
                    var jix = Average3(j, i, x0);
                    var kji = Average3(k, j, i);
                    var lkj = Average3(l, k, j);
                    SetRow(pixels, offset, ix2, ixa, xab, abc);
                    SetRow(pixels, offset + stride, ji2, jix, ix2, ixa);
                    SetRow(pixels, offset + (2 * stride), kj2, kji, ji2, jix);
                    SetRow(pixels, offset + (3 * stride), lk2, lkj, kj2, kji);
                    break;
                }

            case Vp8SubblockMode.HorizontalUp:
                {
                    var ij2 = Average2(i, j);
                    var jk2 = Average2(j, k);
                    var kl2 = Average2(k, l);
                    var ijk = Average3(i, j, k);
                    var jkl = Average3(j, k, l);
                    var kll = Average3(k, l, l);
                    var ll = (byte)l;
                    SetRow(pixels, offset, ij2, ijk, jk2, jkl);
                    SetRow(pixels, offset + stride, jk2, jkl, kl2, kll);
                    SetRow(pixels, offset + (2 * stride), kl2, kll, ll, ll);
                    SetRow(pixels, offset + (3 * stride), ll, ll, ll, ll);
                    break;
                }

            default:
                {
                    var sum = a + b + c + d + i + j + k + l;
                    Fill(4, pixels, offset, stride, (byte)((sum + 4) >> 3));
                    break;
                }
        }
    }

    /// <summary>
    /// 16×16 / 8×8 的 DC 值：两侧都在时是 2·size 个邻居的均值，缺一侧时只用另一侧，两侧都缺时是 128。
    /// </summary>
    private static byte DcValue(int size, ReadOnlySpan<byte> pixels, int offset, int stride, bool hasAbove, bool hasLeft)
    {
        var shift = BitOperations.Log2((uint)size);
        var sum = 0;
        if (hasAbove)
        {
            foreach (var value in pixels.Slice(offset - stride, size))
            {
                sum += value;
            }
        }

        if (hasLeft)
        {
            for (var y = 0; y < size; y++)
            {
                sum += pixels[offset + (y * stride) - 1];
            }
        }

        return (hasAbove, hasLeft) switch
        {
            (true, true) => (byte)((sum + size) >> (shift + 1)),
            (true, false) or (false, true) => (byte)((sum + (size >> 1)) >> shift),
            _ => MidGray,
        };
    }

    /// <summary>TrueMotion：每个像素是 左 + 上 - 左上，裁到 0-255。</summary>
    private static void TrueMotion(int size, Span<byte> pixels, int offset, int stride)
    {
        var above = offset - stride;
        int corner = pixels[above - 1];
        for (var y = 0; y < size; y++)
        {
            var row = offset + (y * stride);
            var leftMinusCorner = pixels[row - 1] - corner;
            for (var x = 0; x < size; x++)
            {
                pixels[row + x] = (byte)Math.Clamp(pixels[above + x] + leftMinusCorner, 0, 255);
            }
        }
    }

    private static void Fill(int size, Span<byte> pixels, int offset, int stride, byte value)
    {
        for (var y = 0; y < size; y++)
        {
            pixels.Slice(offset + (y * stride), size).Fill(value);
        }
    }

    private static void SetRow(Span<byte> pixels, int offset, byte p0, byte p1, byte p2, byte p3)
    {
        var row = pixels.Slice(offset, 4);
        row[0] = p0;
        row[1] = p1;
        row[2] = p2;
        row[3] = p3;
    }

    private static byte Average2(int a, int b) => (byte)((a + b + 1) >> 1);

    private static byte Average3(int a, int b, int c) => (byte)((a + (2 * b) + c + 2) >> 2);
}
