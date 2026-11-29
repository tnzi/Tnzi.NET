namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 反量化与 8×8 反 DCT（ITU-T T.81 A.3.3），定点整数实现。
/// </summary>
/// <remarks>
/// <para>
/// 用 Loeffler-Ligtenberg-Moschytz 的一维分解（偶数部分一次旋转、奇数部分四路共享乘法），先列后行做两遍。
/// 系数是 13 位小数的定点值（cos 常数乘以 2^13 取整），第一遍之后保留 2 位额外精度，第二遍之后去掉全部缩放，
/// 包括二维 DCT 归一化带来的 1/8。这是 JPEG 参考实现里「慢而准」的那一档：结果满足 IEEE 1180 的精度要求，
/// 也与常见解码器的默认输出逐值一致，所以测试可以用很小的容差与它们比对。
/// </para>
/// <para>
/// 损坏的文件可以让系数与量化值的乘积大到让中间结果溢出 32 位；运算显式不检查溢出，溢出只会得到无意义的样本值，
/// 最后一步把结果夹到 0-255，不会越界写，也不会抛异常。
/// </para>
/// </remarks>
internal static class JpegIdct
{
    /// <summary>定点常数的小数位数。</summary>
    private const int ConstBits = 13;

    /// <summary>第一遍之后保留的额外精度位。</summary>
    private const int Pass1Bits = 2;

    /// <summary>第一遍的输出缩放：去掉常数的小数位，保留 <see cref="Pass1Bits"/>。</summary>
    private const int Pass1Shift = ConstBits - Pass1Bits;

    /// <summary>第二遍的输出缩放：去掉常数的小数位、第一遍保留的精度，以及 8 = 2^3 的归一化因子。</summary>
    private const int Pass2Shift = ConstBits + Pass1Bits + 3;

    /// <summary>电平偏移（A.3.1）：8 位样本在 DCT 之前减去 128，反变换之后加回来。</summary>
    private const int LevelShift = 128;

    /// <summary>样本最大值。</summary>
    private const int MaxSample = 255;

    // 以下是 2^13 × 常数（四舍五入）。这些常数来自 LLM 分解里的旋转：
    // sqrt(2)·(cos(a) ± sin(a)) 一类的组合，a 是 π/16 的倍数。
    private const int F0298631336 = 2446;   // sqrt(2) * (-c1 + c3 + c5 - c7)
    private const int F0390180644 = 3196;   // sqrt(2) * (c5 - c3)
    private const int F0541196100 = 4433;   // sqrt(2) * c6
    private const int F0765366865 = 6270;   // sqrt(2) * (c2 - c6)
    private const int F0899976223 = 7373;   // sqrt(2) * (c7 - c3)
    private const int F1175875602 = 9633;   // sqrt(2) * c3
    private const int F1501321110 = 12299;  // sqrt(2) * (c1 + c3 - c5 - c7)
    private const int F1847759065 = 15137;  // sqrt(2) * (-c2 - c6)
    private const int F1961570560 = 16069;  // sqrt(2) * (-c3 - c5)
    private const int F2053119869 = 16819;  // sqrt(2) * (c1 + c3 - c5 + c7)
    private const int F2562915447 = 20995;  // sqrt(2) * (-c1 - c3)
    private const int F3072711026 = 25172;  // sqrt(2) * (c1 + c3 + c5 - c7)

    /// <summary>
    /// 反量化一个块的系数并做反 DCT，把 8×8 个样本写进 <paramref name="output"/>。
    /// </summary>
    /// <param name="coefficients">64 个量化系数（自然顺序）。</param>
    /// <param name="quantization">64 个量化值（自然顺序）。</param>
    /// <param name="output">输出平面，从块的左上角开始。</param>
    /// <param name="stride">输出平面一行的字节数。</param>
    public static void Transform(ReadOnlySpan<short> coefficients, ReadOnlySpan<ushort> quantization, Span<byte> output, int stride)
    {
        Span<int> workspace = stackalloc int[JpegZigZag.BlockSize];

        unchecked
        {
            // 第一遍：按列。全是 0 的 AC 列（很常见）直接展开 DC，结果与完整计算逐值相同
            for (var column = 0; column < 8; column++)
            {
                if (coefficients[8 + column] == 0 && coefficients[16 + column] == 0 && coefficients[24 + column] == 0
                    && coefficients[32 + column] == 0 && coefficients[40 + column] == 0 && coefficients[48 + column] == 0
                    && coefficients[56 + column] == 0)
                {
                    var dc = coefficients[column] * quantization[column] << Pass1Bits;
                    for (var row = 0; row < 8; row++)
                    {
                        workspace[(row * 8) + column] = dc;
                    }

                    continue;
                }

                Transform1D(
                    workspace,
                    column,
                    8,
                    Pass1Shift,
                    coefficients[column] * quantization[column],
                    coefficients[8 + column] * quantization[8 + column],
                    coefficients[16 + column] * quantization[16 + column],
                    coefficients[24 + column] * quantization[24 + column],
                    coefficients[32 + column] * quantization[32 + column],
                    coefficients[40 + column] * quantization[40 + column],
                    coefficients[48 + column] * quantization[48 + column],
                    coefficients[56 + column] * quantization[56 + column]);
            }

            // 第二遍：按行，写回工作区之后加电平偏移、夹到 0-255
            for (var row = 0; row < 8; row++)
            {
                var at = row * 8;
                var line = workspace.Slice(at, 8);
                var target = output.Slice(row * stride, 8);

                if (line[1] == 0 && line[2] == 0 && line[3] == 0 && line[4] == 0 && line[5] == 0 && line[6] == 0 && line[7] == 0)
                {
                    target.Fill(Clamp(Descale(line[0], Pass1Bits + 3) + LevelShift));
                    continue;
                }

                Transform1D(workspace, at, 1, Pass2Shift, line[0], line[1], line[2], line[3], line[4], line[5], line[6], line[7]);
                for (var i = 0; i < 8; i++)
                {
                    target[i] = Clamp(line[i] + LevelShift);
                }
            }
        }
    }

    /// <summary>
    /// 一维 8 点反 DCT：输入 8 个值，结果按 <paramref name="shift"/> 四舍五入缩放后写回
    /// <paramref name="data"/> 里从 <paramref name="offset"/> 开始、间隔 <paramref name="step"/> 的 8 个位置。
    /// </summary>
    private static void Transform1D(Span<int> data, int offset, int step, int shift, int x0, int x1, int x2, int x3, int x4, int x5, int x6, int x7)
    {
        unchecked
        {
            // 偶数部分：x2、x6 一次旋转，x0、x4 和差
            var rotation = (x2 + x6) * F0541196100;
            var even2 = rotation - (x6 * F1847759065);
            var even3 = rotation + (x2 * F0765366865);

            var sum04 = (x0 + x4) << ConstBits;
            var diff04 = (x0 - x4) << ConstBits;

            var e0 = sum04 + even3;
            var e3 = sum04 - even3;
            var e1 = diff04 + even2;
            var e2 = diff04 - even2;

            // 奇数部分：x7、x5、x3、x1 两两组合，四个乘法共享一次 (z3 + z4) 的旋转
            var z1 = x7 + x1;
            var z2 = x5 + x3;
            var z3 = x7 + x3;
            var z4 = x5 + x1;
            var shared = (z3 + z4) * F1175875602;

            var o0 = x7 * F0298631336;
            var o1 = x5 * F2053119869;
            var o2 = x3 * F3072711026;
            var o3 = x1 * F1501321110;
            z1 *= -F0899976223;
            z2 *= -F2562915447;
            z3 = (z3 * -F1961570560) + shared;
            z4 = (z4 * -F0390180644) + shared;

            o0 += z1 + z3;
            o1 += z2 + z4;
            o2 += z2 + z3;
            o3 += z1 + z4;

            data[offset] = Descale(e0 + o3, shift);
            data[offset + (7 * step)] = Descale(e0 - o3, shift);
            data[offset + step] = Descale(e1 + o2, shift);
            data[offset + (6 * step)] = Descale(e1 - o2, shift);
            data[offset + (2 * step)] = Descale(e2 + o1, shift);
            data[offset + (5 * step)] = Descale(e2 - o1, shift);
            data[offset + (3 * step)] = Descale(e3 + o0, shift);
            data[offset + (4 * step)] = Descale(e3 - o0, shift);
        }
    }

    /// <summary>右移 <paramref name="shift"/> 位并四舍五入。</summary>
    private static int Descale(int value, int shift) => unchecked((value + (1 << (shift - 1))) >> shift);

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, MaxSample);
}
