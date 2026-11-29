namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8 的反变换（RFC 6386 第 14.3-14.4 节）：4×4 反 DCT 与 Y2 的反 Walsh-Hadamard 变换。
/// </summary>
/// <remarks>
/// 规范把这两个变换定义成逐位精确的整数运算，任何符合规范的解码器结果都相同，这里按规范的顺序实现
/// （先竖直一遍，再水平一遍并带舍入）。系数来自 16 位有符号数，中间值在 32 位里运算，最后裁到 0-255，
/// 所以对任意输入都不会越界。
/// </remarks>
internal static class Vp8Transform
{
    /// <summary>√2·cos(π/8) - 1 的 16 位定点值（RFC 6386 第 14.3 节 cospi8sqrt2minus1）。</summary>
    private const int CosineMinusOne = 20091;

    /// <summary>√2·sin(π/8) 的 16 位定点值（RFC 6386 第 14.3 节 sinpi8sqrt2）。</summary>
    private const int Sine = 35468;

    /// <summary>
    /// Y2 块的反 WHT，结果依次写进 16 个 Y 块的第 0 个系数（第 i 个结果写到 <c>coefficients[i * 16]</c>）。
    /// </summary>
    /// <param name="input">16 个反量化后的 Y2 系数（光栅顺序）。</param>
    /// <param name="coefficients">宏块的系数缓冲区。</param>
    public static void InverseWalsh(ReadOnlySpan<short> input, Span<short> coefficients)
    {
        Span<int> temp = stackalloc int[16];
        for (var i = 0; i < 4; i++)
        {
            var a1 = input[i] + input[12 + i];
            var b1 = input[4 + i] + input[8 + i];
            var c1 = input[4 + i] - input[8 + i];
            var d1 = input[i] - input[12 + i];
            temp[i] = a1 + b1;
            temp[4 + i] = c1 + d1;
            temp[8 + i] = a1 - b1;
            temp[12 + i] = d1 - c1;
        }

        for (var i = 0; i < 4; i++)
        {
            var row = temp.Slice(i * 4, 4);
            var a1 = row[0] + row[3];
            var b1 = row[1] + row[2];
            var c1 = row[1] - row[2];
            var d1 = row[0] - row[3];
            var block = i * 4 * Vp8ResidualReader.CoefficientsPerBlock;
            coefficients[block] = (short)((a1 + b1 + 3) >> 3);
            coefficients[block + Vp8ResidualReader.CoefficientsPerBlock] = (short)((c1 + d1 + 3) >> 3);
            coefficients[block + (2 * Vp8ResidualReader.CoefficientsPerBlock)] = (short)((a1 - b1 + 3) >> 3);
            coefficients[block + (3 * Vp8ResidualReader.CoefficientsPerBlock)] = (short)((d1 - c1 + 3) >> 3);
        }
    }

    /// <summary>
    /// 按块的内容把残差加到预测值上：全零什么都不做，只有 DC 时走快速路径，否则做完整的反 DCT。
    /// </summary>
    /// <param name="content">块的内容。</param>
    /// <param name="block">16 个系数（光栅顺序）。</param>
    /// <param name="pixels">预测值所在的缓冲区，结果就地写回。</param>
    /// <param name="offset">块左上角在 <paramref name="pixels"/> 里的位置。</param>
    /// <param name="stride">行距。</param>
    public static void AddResidual(Vp8BlockContent content, ReadOnlySpan<short> block, Span<byte> pixels, int offset, int stride)
    {
        switch (content)
        {
            case Vp8BlockContent.DcOnly:
                AddDc(block[0], pixels, offset, stride);
                break;
            case Vp8BlockContent.Full:
                AddInverseDct(block, pixels, offset, stride);
                break;
            default:
                break;
        }
    }

    /// <summary>只有 DC 时反 DCT 的结果：每个像素都加 (DC + 4) >> 3。</summary>
    private static void AddDc(int dc, Span<byte> pixels, int offset, int stride)
    {
        var delta = (dc + 4) >> 3;
        for (var y = 0; y < 4; y++)
        {
            var row = pixels.Slice(offset + (y * stride), 4);
            for (var x = 0; x < 4; x++)
            {
                row[x] = ClampToByte(row[x] + delta);
            }
        }
    }

    /// <summary>完整的 4×4 反 DCT（RFC 6386 第 14.3 节 vp8_short_idct4x4llm_c），结果加到预测值上。</summary>
    private static void AddInverseDct(ReadOnlySpan<short> input, Span<byte> pixels, int offset, int stride)
    {
        Span<int> temp = stackalloc int[16];

        // 竖直一遍：对每一列
        for (var i = 0; i < 4; i++)
        {
            int i0 = input[i];
            int i1 = input[4 + i];
            int i2 = input[8 + i];
            int i3 = input[12 + i];
            var a1 = i0 + i2;
            var b1 = i0 - i2;
            var c1 = MultiplySine(i1) - MultiplyCosine(i3);
            var d1 = MultiplyCosine(i1) + MultiplySine(i3);
            temp[i] = a1 + d1;
            temp[4 + i] = b1 + c1;
            temp[8 + i] = b1 - c1;
            temp[12 + i] = a1 - d1;
        }

        // 水平一遍：对每一行，带舍入除以 8，再加到预测值上
        for (var y = 0; y < 4; y++)
        {
            var row = temp.Slice(y * 4, 4);
            var a1 = row[0] + row[2];
            var b1 = row[0] - row[2];
            var c1 = MultiplySine(row[1]) - MultiplyCosine(row[3]);
            var d1 = MultiplyCosine(row[1]) + MultiplySine(row[3]);
            var target = pixels.Slice(offset + (y * stride), 4);
            target[0] = ClampToByte(target[0] + ((a1 + d1 + 4) >> 3));
            target[1] = ClampToByte(target[1] + ((b1 + c1 + 4) >> 3));
            target[2] = ClampToByte(target[2] + ((b1 - c1 + 4) >> 3));
            target[3] = ClampToByte(target[3] + ((a1 - d1 + 4) >> 3));
        }
    }

    private static int MultiplyCosine(int value) => value + ((value * CosineMinusOne) >> 16);

    private static int MultiplySine(int value) => (value * Sine) >> 16;

    private static byte ClampToByte(int value) => (byte)Math.Clamp(value, 0, 255);
}
