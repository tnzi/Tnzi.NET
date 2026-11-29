namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 8×8 正向 DCT（ITU-T T.81 A.3.3），定点整数实现，与 <see cref="JpegIdct"/> 同一种分解。
/// </summary>
/// <remarks>
/// 用 Loeffler-Ligtenberg-Moschytz 分解：每个一维变换先做蝶形和差，偶数部分一次旋转，奇数部分四路共享乘法。
/// 常数是 13 位小数的定点值；第一遍（行）之后保留 2 位额外精度，第二遍（列）之后去掉它们。
/// 输出比标准定义的 DCT 系数大 8 倍（省掉了归一化的除法），量化时把这个 8 并进除数。
/// </remarks>
internal static class JpegForwardDct
{
    /// <summary>输出相对标准 DCT 系数的倍数，量化时并进除数。</summary>
    public const int OutputScale = 8;

    private const int ConstBits = 13;
    private const int Pass1Bits = 2;

    // 2^13 × 常数（四舍五入），与反变换共用同一组旋转常数
    private const int F0298631336 = 2446;
    private const int F0390180644 = 3196;
    private const int F0541196100 = 4433;
    private const int F0765366865 = 6270;
    private const int F0899976223 = 7373;
    private const int F1175875602 = 9633;
    private const int F1501321110 = 12299;
    private const int F1847759065 = 15137;
    private const int F1961570560 = 16069;
    private const int F2053119869 = 16819;
    private const int F2562915447 = 20995;
    private const int F3072711026 = 25172;

    /// <summary>
    /// 就地变换一个块：输入是减过 128 的样本（行优先），输出是放大 8 倍的 DCT 系数（自然顺序）。
    /// </summary>
    public static void Transform(Span<int> block)
    {
        for (var row = 0; row < 8; row++)
        {
            Transform1D(block, row * 8, 1, isFirstPass: true);
        }

        for (var column = 0; column < 8; column++)
        {
            Transform1D(block, column, 8, isFirstPass: false);
        }
    }

    /// <summary>
    /// 一维 8 点正向 DCT。第一遍的 DC、第四项只左移保留精度，其余项按 ConstBits - Pass1Bits 缩放；
    /// 第二遍把保留的精度连同常数的小数位一起去掉。
    /// </summary>
    private static void Transform1D(Span<int> data, int offset, int step, bool isFirstPass)
    {
        var d0 = data[offset];
        var d1 = data[offset + step];
        var d2 = data[offset + (2 * step)];
        var d3 = data[offset + (3 * step)];
        var d4 = data[offset + (4 * step)];
        var d5 = data[offset + (5 * step)];
        var d6 = data[offset + (6 * step)];
        var d7 = data[offset + (7 * step)];

        // 蝶形：首尾和差
        var s07 = d0 + d7;
        var t07 = d0 - d7;
        var s16 = d1 + d6;
        var t16 = d1 - d6;
        var s25 = d2 + d5;
        var t25 = d2 - d5;
        var s34 = d3 + d4;
        var t34 = d3 - d4;

        // 偶数部分
        var e0 = s07 + s34;
        var e3 = s07 - s34;
        var e1 = s16 + s25;
        var e2 = s16 - s25;

        var scaleShift = isFirstPass ? ConstBits - Pass1Bits : ConstBits + Pass1Bits;
        if (isFirstPass)
        {
            data[offset] = (e0 + e1) << Pass1Bits;
            data[offset + (4 * step)] = (e0 - e1) << Pass1Bits;
        }
        else
        {
            data[offset] = Descale(e0 + e1, Pass1Bits);
            data[offset + (4 * step)] = Descale(e0 - e1, Pass1Bits);
        }

        var rotation = (e2 + e3) * F0541196100;
        data[offset + (2 * step)] = Descale(rotation + (e3 * F0765366865), scaleShift);
        data[offset + (6 * step)] = Descale(rotation - (e2 * F1847759065), scaleShift);

        // 奇数部分
        var z1 = t34 + t07;
        var z2 = t25 + t16;
        var z3 = t34 + t16;
        var z4 = t25 + t07;
        var shared = (z3 + z4) * F1175875602;

        var o4 = t34 * F0298631336;
        var o5 = t25 * F2053119869;
        var o6 = t16 * F3072711026;
        var o7 = t07 * F1501321110;
        z1 *= -F0899976223;
        z2 *= -F2562915447;
        z3 = (z3 * -F1961570560) + shared;
        z4 = (z4 * -F0390180644) + shared;

        data[offset + (7 * step)] = Descale(o4 + z1 + z3, scaleShift);
        data[offset + (5 * step)] = Descale(o5 + z2 + z4, scaleShift);
        data[offset + (3 * step)] = Descale(o6 + z2 + z3, scaleShift);
        data[offset + step] = Descale(o7 + z1 + z4, scaleShift);
    }

    private static int Descale(int value, int shift) => (value + (1 << (shift - 1))) >> shift;
}
