namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 把解码完的分量平面上采样、换算成 RGBA，组装成 <see cref="RasterImage"/>。
/// </summary>
/// <remarks>
/// <para>
/// YCbCr 按 JFIF 1.02 的全范围公式换算（R = Y + 1.402 Cr'，G = Y - 0.34414 Cb' - 0.71414 Cr'，B = Y + 1.772 Cb'，
/// Cb' = Cb - 128），16 位小数定点、四舍五入，与常见解码器的整数实现逐值一致。
/// </para>
/// <para>
/// 四分量图片按 Adobe 的约定解释：Photoshop 写出的 CMYK 与 YCCK JPEG 存的是<b>反相</b>的油墨量（255 表示没有油墨），
/// 实际流通的四分量 JPEG 几乎都来自这个约定。没有颜色管理时按 R = (255 - C)(255 - K) / 255 这个朴素公式换成 RGB，
/// 只求颜色大致正确，不做印刷色域的精确还原。
/// </para>
/// </remarks>
internal static class JpegColorConverter
{
    /// <summary>定点换算的小数位数。</summary>
    private const int ScaleBits = 16;

    /// <summary>四舍五入用的半个单位。</summary>
    private const int Half = 1 << (ScaleBits - 1);

    /// <summary>色差分量的中点（A.3.1 的电平偏移）。</summary>
    private const int ChromaCenter = 128;

    /// <summary>样本最大值。</summary>
    private const int MaxSample = 255;

    // JFIF 1.02 的 YCbCr → RGB 系数 × 2^16（四舍五入）
    private const int CrToR = 91881;    // 1.40200
    private const int CbToG = 22554;    // 0.34414
    private const int CrToG = 46802;    // 0.71414
    private const int CbToB = 116130;   // 1.77200

    /// <summary>
    /// 组装成图。
    /// </summary>
    /// <param name="frame">帧（每个分量的样本平面已经填好）。</param>
    /// <param name="colorSpace">分量的颜色空间。</param>
    /// <param name="cancellationToken">取消令牌，每行检查一次。</param>
    public static RasterImage ToImage(JpegFrame frame, JpegColorSpace colorSpace, CancellationToken cancellationToken)
    {
        var width = frame.Width;
        var height = frame.Height;
        var components = frame.Components;

        var upsamplers = new JpegUpsampler[components.Length];
        for (var i = 0; i < components.Length; i++)
        {
            upsamplers[i] = new JpegUpsampler(components[i], frame);
        }

        var pixels = new Rgba32[width * height];
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var output = pixels.AsSpan(y * width, width);
            switch (colorSpace)
            {
                case JpegColorSpace.Grayscale:
                    WriteGray(upsamplers[0].GetRow(y), output);
                    break;
                case JpegColorSpace.YCbCr:
                    WriteYCbCr(upsamplers[0].GetRow(y), upsamplers[1].GetRow(y), upsamplers[2].GetRow(y), output);
                    break;
                case JpegColorSpace.Rgb:
                    WriteRgb(upsamplers[0].GetRow(y), upsamplers[1].GetRow(y), upsamplers[2].GetRow(y), output);
                    break;
                case JpegColorSpace.Cmyk:
                    WriteCmyk(upsamplers[0].GetRow(y), upsamplers[1].GetRow(y), upsamplers[2].GetRow(y), upsamplers[3].GetRow(y), output);
                    break;
                default:
                    WriteYcck(upsamplers[0].GetRow(y), upsamplers[1].GetRow(y), upsamplers[2].GetRow(y), upsamplers[3].GetRow(y), output);
                    break;
            }
        }

        return new RasterImage(width, height, pixels);
    }

    private static void WriteGray(ReadOnlySpan<byte> luma, Span<Rgba32> output)
    {
        for (var x = 0; x < output.Length; x++)
        {
            var value = luma[x];
            output[x] = new Rgba32(value, value, value);
        }
    }

    private static void WriteRgb(ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue, Span<Rgba32> output)
    {
        for (var x = 0; x < output.Length; x++)
        {
            output[x] = new Rgba32(red[x], green[x], blue[x]);
        }
    }

    private static void WriteYCbCr(ReadOnlySpan<byte> luma, ReadOnlySpan<byte> blueDiff, ReadOnlySpan<byte> redDiff, Span<Rgba32> output)
    {
        for (var x = 0; x < output.Length; x++)
        {
            var (r, g, b) = YCbCrToRgb(luma[x], blueDiff[x], redDiff[x]);
            output[x] = new Rgba32(r, g, b);
        }
    }

    /// <summary>
    /// Adobe 反相 CMYK：存储值 s = 255 - 油墨量，所以 R = sC × sK / 255（四舍五入）。
    /// </summary>
    private static void WriteCmyk(ReadOnlySpan<byte> cyan, ReadOnlySpan<byte> magenta, ReadOnlySpan<byte> yellow, ReadOnlySpan<byte> black, Span<Rgba32> output)
    {
        for (var x = 0; x < output.Length; x++)
        {
            var k = black[x];
            output[x] = new Rgba32(InkToChannel(cyan[x], k), InkToChannel(magenta[x], k), InkToChannel(yellow[x], k));
        }
    }

    /// <summary>
    /// YCCK：前三个分量按 YCbCr 公式还原出（反相的）CMY 的补，即存储值 255 - R'，再按反相 CMYK 处理。
    /// </summary>
    private static void WriteYcck(ReadOnlySpan<byte> luma, ReadOnlySpan<byte> blueDiff, ReadOnlySpan<byte> redDiff, ReadOnlySpan<byte> black, Span<Rgba32> output)
    {
        for (var x = 0; x < output.Length; x++)
        {
            var (r, g, b) = YCbCrToRgb(luma[x], blueDiff[x], redDiff[x]);
            var k = black[x];
            output[x] = new Rgba32(
                InkToChannel((byte)(MaxSample - r), k),
                InkToChannel((byte)(MaxSample - g), k),
                InkToChannel((byte)(MaxSample - b), k));
        }
    }

    private static (byte R, byte G, byte B) YCbCrToRgb(int y, int cb, int cr)
    {
        cb -= ChromaCenter;
        cr -= ChromaCenter;
        var r = y + (((CrToR * cr) + Half) >> ScaleBits);
        var g = y + (((-CbToG * cb) - (CrToG * cr) + Half) >> ScaleBits);
        var b = y + (((CbToB * cb) + Half) >> ScaleBits);
        return (Clamp(r), Clamp(g), Clamp(b));
    }

    /// <summary>反相存储的油墨与反相存储的 K 相乘：round(s × k / 255)。</summary>
    private static byte InkToChannel(int stored, int black) => (byte)(((stored * black) + (MaxSample / 2)) / MaxSample);

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, MaxSample);
}
