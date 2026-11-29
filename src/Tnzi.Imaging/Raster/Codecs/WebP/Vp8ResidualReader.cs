namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 从 DCT 分区读出一个宏块的残差系数并反量化（RFC 6386 第 13 节），维护「相邻块是否有非零系数」的上下文。
/// </summary>
/// <remarks>
/// <para>
/// 系数缓冲区布局：16 个 Y 块（0-255）、4 个 U 块（256-319）、4 个 V 块（320-383），每块 16 个系数按光栅顺序。
/// 16×16 预测的宏块另有一个 Y2 块，它的反 WHT 结果写进各 Y 块的第 0 个系数。
/// </para>
/// <para>
/// 安全性：每个块最多解 16 个位置，token 树与附加位都是定长的，所以每块的工作量有固定上限；
/// 解出的值乘以步长后按 16 位有符号数存放（与 libwebp 相同的环绕），之后的反变换在 32 位整数里做、结果再裁到 0-255，
/// 任何输入都不会让下标越界。读到分区末尾之后解出的是零（见 <see cref="Vp8BoolDecoder"/>），由调用方据此拒绝。
/// </para>
/// </remarks>
internal sealed class Vp8ResidualReader
{
    /// <summary>每块的系数个数。</summary>
    public const int CoefficientsPerBlock = 16;

    /// <summary>一个宏块的 Y、U、V 系数总数（16 + 4 + 4 块）。</summary>
    public const int CoefficientCount = 24 * CoefficientsPerBlock;

    /// <summary>U 块在系数缓冲区里的起点。</summary>
    public const int UOffset = 16 * CoefficientsPerBlock;

    /// <summary>V 块在系数缓冲区里的起点。</summary>
    public const int VOffset = 20 * CoefficientsPerBlock;

    /// <summary>一个宏块的块数：16 个 Y、4 个 U、4 个 V（块内容数组按这个顺序）。</summary>
    public const int BlockCount = 24;

    /// <summary>块类型：16×16 预测宏块里去掉 DC 的 Y 块（RFC 6386 第 13.3 节）。</summary>
    private const int TypeLumaWithoutDc = 0;

    /// <summary>块类型：Y2。</summary>
    private const int TypeY2 = 1;

    /// <summary>块类型：色度。</summary>
    private const int TypeChroma = 2;

    /// <summary>块类型：B_PRED 宏块里带 DC 的 Y 块。</summary>
    private const int TypeLumaWithDc = 3;

    /// <summary>一个块类型下的概率个数（8 频带 × 3 上下文 × 11 节点）。</summary>
    private const int ProbabilitiesPerType = Vp8Tables.BandCount * ProbabilitiesPerBand;

    /// <summary>一个频带下的概率个数。</summary>
    private const int ProbabilitiesPerBand = Vp8Tables.ContextCount * Vp8Tables.TokenProbabilityCount;

    /// <summary>DCT_CAT1 附加位的概率与基值（RFC 6386 第 13.2 节）。</summary>
    private const int Category1Probability = 159;

    /// <summary>DCT_CAT1 的基值。</summary>
    private const int Category1Base = 5;

    /// <summary>DCT_CAT2 两个附加位的概率。</summary>
    private const int Category2HighProbability = 165;

    /// <summary>DCT_CAT2 第二个附加位的概率。</summary>
    private const int Category2LowProbability = 145;

    /// <summary>DCT_CAT2 的基值。</summary>
    private const int Category2Base = 7;

    /// <summary>DCT_CAT3 的基值；CAT3-6 的基值是 3 + (8 &lt;&lt; k)，k = 0-3。</summary>
    private const int Category3To6BaseOffset = 3;

    /// <summary>符号位的概率。</summary>
    private const int SignProbability = 128;

    private readonly byte[] _probabilities;
    private readonly byte[] _aboveY;
    private readonly byte[] _aboveU;
    private readonly byte[] _aboveV;
    private readonly byte[] _aboveY2;
    private readonly byte[] _leftY = new byte[4];
    private readonly byte[] _leftU = new byte[2];
    private readonly byte[] _leftV = new byte[2];
    private readonly short[] _y2 = new short[CoefficientsPerBlock];
    private byte _leftY2;

    /// <summary>
    /// 新建读取器。
    /// </summary>
    /// <param name="coefficientProbabilities">帧头给出的系数概率。</param>
    /// <param name="macroblockColumns">宏块列数（已由尺寸校验得出）。</param>
    public Vp8ResidualReader(byte[] coefficientProbabilities, int macroblockColumns)
    {
        Check.NotNull(coefficientProbabilities);
        if (coefficientProbabilities.Length != Vp8Tables.CoefficientProbabilityLength)
        {
            throw new ArgumentException("The coefficient probability table has the wrong length.", nameof(coefficientProbabilities));
        }

        _probabilities = coefficientProbabilities;
        _aboveY = new byte[macroblockColumns * 4];
        _aboveU = new byte[macroblockColumns * 2];
        _aboveV = new byte[macroblockColumns * 2];
        _aboveY2 = new byte[macroblockColumns];
    }

    /// <summary>新的一行宏块开始：左侧上下文清零（帧左边之外视为没有非零系数）。</summary>
    public void StartRow()
    {
        Array.Clear(_leftY);
        Array.Clear(_leftU);
        Array.Clear(_leftV);
        _leftY2 = 0;
    }

    /// <summary>
    /// 跳过的宏块（编码器声明没有系数）：上下文按「没有非零系数」更新，所有块都标为全零。
    /// </summary>
    /// <remarks>B_PRED 宏块没有 Y2 块，它的 Y2 上下文保持不变。</remarks>
    public void Skip(int macroblockX, bool subblockPredicted, Span<Vp8BlockContent> content)
    {
        _aboveY.AsSpan(macroblockX * 4, 4).Clear();
        _aboveU.AsSpan(macroblockX * 2, 2).Clear();
        _aboveV.AsSpan(macroblockX * 2, 2).Clear();
        Array.Clear(_leftY);
        Array.Clear(_leftU);
        Array.Clear(_leftV);
        if (!subblockPredicted)
        {
            _aboveY2[macroblockX] = 0;
            _leftY2 = 0;
        }

        content.Clear();
    }

    /// <summary>
    /// 读出一个宏块的全部残差。
    /// </summary>
    /// <param name="tokens">这一行宏块所在的 DCT 分区。</param>
    /// <param name="macroblockX">宏块列。</param>
    /// <param name="subblockPredicted">是否 B_PRED（决定有没有 Y2 块与 Y 块的类型）。</param>
    /// <param name="steps">这个宏块所在段的反量化步长。</param>
    /// <param name="coefficients">长度 <see cref="CoefficientCount"/> 的输出缓冲区，先被清零。</param>
    /// <param name="content">长度 <see cref="BlockCount"/> 的输出：每块要做哪种反变换。</param>
    /// <returns>是否有任何一块不全为零（决定 16×16 宏块的内部边缘要不要环路滤波）。</returns>
    public bool Read(Vp8BoolDecoder tokens, int macroblockX, bool subblockPredicted, Vp8DequantFactors steps, Span<short> coefficients, Span<Vp8BlockContent> content)
    {
        coefficients[..CoefficientCount].Clear();
        var any = false;
        int lumaType;
        int first;

        if (!subblockPredicted)
        {
            var y2 = _y2.AsSpan();
            y2.Clear();
            var context = _aboveY2[macroblockX] + _leftY2;
            var count = ReadBlock(tokens, TypeY2, context, 0, steps.Y2Dc, steps.Y2Ac, y2);
            var flag = (byte)(count > 0 ? 1 : 0);
            _aboveY2[macroblockX] = flag;
            _leftY2 = flag;
            if (count > 0)
            {
                Vp8Transform.InverseWalsh(y2, coefficients);
            }

            lumaType = TypeLumaWithoutDc;
            first = 1;
        }
        else
        {
            lumaType = TypeLumaWithDc;
            first = 0;
        }

        var above = _aboveY.AsSpan(macroblockX * 4, 4);
        for (var y = 0; y < 4; y++)
        {
            var left = _leftY[y];
            for (var x = 0; x < 4; x++)
            {
                var block = (y * 4) + x;
                var output = coefficients.Slice(block * CoefficientsPerBlock, CoefficientsPerBlock);
                var count = ReadBlock(tokens, lumaType, left + above[x], first, steps.Y1Dc, steps.Y1Ac, output);
                left = (byte)(count > first ? 1 : 0);
                above[x] = left;
                content[block] = Classify(count, output);
                any |= content[block] != Vp8BlockContent.None;
            }

            _leftY[y] = left;
        }

        any |= ReadChroma(tokens, _aboveU.AsSpan(macroblockX * 2, 2), _leftU, steps, coefficients[UOffset..], content.Slice(16, 4));
        any |= ReadChroma(tokens, _aboveV.AsSpan(macroblockX * 2, 2), _leftV, steps, coefficients[VOffset..], content.Slice(20, 4));
        return any;
    }

    private bool ReadChroma(Vp8BoolDecoder tokens, Span<byte> above, Span<byte> left, Vp8DequantFactors steps, Span<short> coefficients, Span<Vp8BlockContent> content)
    {
        var any = false;
        for (var y = 0; y < 2; y++)
        {
            var l = left[y];
            for (var x = 0; x < 2; x++)
            {
                var block = (y * 2) + x;
                var output = coefficients.Slice(block * CoefficientsPerBlock, CoefficientsPerBlock);
                var count = ReadBlock(tokens, TypeChroma, l + above[x], 0, steps.UvDc, steps.UvAc, output);
                l = (byte)(count > 0 ? 1 : 0);
                above[x] = l;
                content[block] = Classify(count, output);
                any |= content[block] != Vp8BlockContent.None;
            }

            left[y] = l;
        }

        return any;
    }

    /// <summary>
    /// 解出一个块的系数（RFC 6386 第 13.2-13.3 节），返回「最后一个解过的位置 + 1」：
    /// 遇到块结束（EOB）时是当时的位置，一直解到第 16 个位置时是 16。
    /// </summary>
    /// <remarks>
    /// ZERO token 之后不可能紧跟 EOB，所以那之后直接从「是不是零」开始读；
    /// 下一个位置的上下文由刚解出的值决定：零为 0，±1 为 1，更大为 2。
    /// </remarks>
    private int ReadBlock(Vp8BoolDecoder tokens, int type, int context, int first, int dcStep, int acStep, Span<short> output)
    {
        var probabilities = _probabilities.AsSpan(type * ProbabilitiesPerType, ProbabilitiesPerType);
        var bands = Vp8Tables.CoefficientBands;
        var zigzag = Vp8Tables.Zigzag;
        var n = first;
        var p = probabilities.Slice((bands[n] * ProbabilitiesPerBand) + (context * Vp8Tables.TokenProbabilityCount), Vp8Tables.TokenProbabilityCount);

        while (n < CoefficientsPerBlock)
        {
            if (!tokens.ReadBit(p[0]))
            {
                return n;
            }

            while (!tokens.ReadBit(p[1]))
            {
                n++;
                if (n == CoefficientsPerBlock)
                {
                    return CoefficientsPerBlock;
                }

                p = probabilities.Slice(bands[n] * ProbabilitiesPerBand, Vp8Tables.TokenProbabilityCount);
            }

            int value;
            int nextContext;
            if (!tokens.ReadBit(p[2]))
            {
                value = 1;
                nextContext = 1;
            }
            else
            {
                value = ReadLargeValue(tokens, p);
                nextContext = 2;
            }

            if (tokens.ReadBit(SignProbability))
            {
                value = -value;
            }

            output[zigzag[n]] = (short)(value * (n > 0 ? acStep : dcStep));
            n++;
            p = probabilities.Slice((bands[n] * ProbabilitiesPerBand) + (nextContext * Vp8Tables.TokenProbabilityCount), Vp8Tables.TokenProbabilityCount);
        }

        return CoefficientsPerBlock;
    }

    /// <summary>
    /// 绝对值至少为 2 的 token：TWO、THREE、FOUR 与 DCT_CAT1-6（RFC 6386 第 13.2 节 coeff_tree 的右半）。
    /// </summary>
    private static int ReadLargeValue(Vp8BoolDecoder tokens, ReadOnlySpan<byte> p)
    {
        if (!tokens.ReadBit(p[3]))
        {
            if (!tokens.ReadBit(p[4]))
            {
                return 2;
            }

            return 3 + (tokens.ReadBit(p[5]) ? 1 : 0);
        }

        if (!tokens.ReadBit(p[6]))
        {
            if (!tokens.ReadBit(p[7]))
            {
                return Category1Base + (tokens.ReadBit(Category1Probability) ? 1 : 0);
            }

            var high = tokens.ReadBit(Category2HighProbability) ? 2 : 0;
            return Category2Base + high + (tokens.ReadBit(Category2LowProbability) ? 1 : 0);
        }

        var upper = tokens.ReadBit(p[8]) ? 1 : 0;
        var lower = tokens.ReadBit(p[9 + upper]) ? 1 : 0;
        var category = (2 * upper) + lower;
        var extra = category switch
        {
            0 => Vp8Tables.Category3Probabilities,
            1 => Vp8Tables.Category4Probabilities,
            2 => Vp8Tables.Category5Probabilities,
            _ => Vp8Tables.Category6Probabilities,
        };

        var value = 0;
        foreach (var probability in extra)
        {
            value = (value << 1) | (tokens.ReadBit(probability) ? 1 : 0);
        }

        return value + Category3To6BaseOffset + (8 << category);
    }

    /// <summary>
    /// 解过第 2 个位置就有 AC；否则只看第 0 个系数（16×16 宏块里它来自 Y2 的反 WHT）是否非零。
    /// </summary>
    /// <remarks>判定只看反量化之后的值，与 libwebp 一致：一个解出的非零值乘上步长后在 16 位里环绕成 0，算作全零。</remarks>
    private static Vp8BlockContent Classify(int count, ReadOnlySpan<short> block)
    {
        if (count > 1)
        {
            return Vp8BlockContent.Full;
        }

        return block[0] != 0 ? Vp8BlockContent.DcOnly : Vp8BlockContent.None;
    }
}
