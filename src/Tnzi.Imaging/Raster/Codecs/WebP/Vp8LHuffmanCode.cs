namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 编码端的一个前缀码：由符号频率建出限长的 Huffman 码长，再按规范码规则分配码字。
/// </summary>
/// <remarks>
/// <para>
/// 限长的办法：先按真实频率建树，最深的叶子超过上限时把所有频率抬到一个下限之上再建，下限每次翻倍，
/// 直到树深不超过上限（频率全相等时树深是 ⌈log2 n⌉，必然满足，所以循环有界）。
/// Huffman 树总是完整的，于是解码端的完整性校验必然通过。
/// </para>
/// <para>
/// 只用到 0 或 1 个符号的码写成单符号码，数据里不占任何位（与 <see cref="Vp8LPrefixCode"/> 的解码一致）。
/// </para>
/// </remarks>
internal sealed class Vp8LHuffmanCode
{
    private readonly int[] _codes;
    private readonly byte[] _bitLengths;

    private Vp8LHuffmanCode(byte[] lengths, int usedSymbols, int[] codes, byte[] bitLengths)
    {
        Lengths = lengths;
        UsedSymbols = usedSymbols;
        _codes = codes;
        _bitLengths = bitLengths;
    }

    /// <summary>每个符号的码长（写进码流头的那一份；单符号码里那个符号的码长为 1）。</summary>
    public byte[] Lengths { get; }

    /// <summary>频率非零的符号个数。</summary>
    public int UsedSymbols { get; }

    /// <summary>
    /// 由频率建码。
    /// </summary>
    /// <param name="histogram">每个符号出现的次数，下标即符号。</param>
    /// <param name="maxLength">最长码长。</param>
    public static Vp8LHuffmanCode FromHistogram(ReadOnlySpan<long> histogram, int maxLength)
    {
        var lengths = new byte[histogram.Length];
        var used = 0;
        var lastUsed = -1;
        for (var i = 0; i < histogram.Length; i++)
        {
            if (histogram[i] > 0)
            {
                used++;
                lastUsed = i;
            }
        }

        if (used == 1)
        {
            lengths[lastUsed] = 1;
        }
        else if (used > 1)
        {
            BuildLimitedLengths(histogram, used, maxLength, lengths);
        }

        var codes = new int[histogram.Length];
        var bitLengths = used > 1 ? lengths : new byte[histogram.Length];
        if (used > 1)
        {
            AssignCanonicalCodes(lengths, codes);
        }

        return new Vp8LHuffmanCode(lengths, used, codes, bitLengths);
    }

    /// <summary>写一个符号的码字（单符号码什么都不写）。</summary>
    public void WriteSymbol(Vp8LBitWriter writer, int symbol) => writer.WriteBits((uint)_codes[symbol], _bitLengths[symbol]);

    /// <summary>一个符号的码长（数据里实际占的位数，估算代价用）。</summary>
    public int BitLength(int symbol) => _bitLengths[symbol];

    private static void BuildLimitedLengths(ReadOnlySpan<long> histogram, int used, int maxLength, byte[] lengths)
    {
        var symbols = new int[used];
        var n = 0;
        for (var i = 0; i < histogram.Length; i++)
        {
            if (histogram[i] > 0)
            {
                symbols[n++] = i;
            }
        }

        var weights = new long[(2 * used) - 1];
        var parents = new int[(2 * used) - 1];
        var depths = new int[(2 * used) - 1];
        var order = new int[used];

        for (var floor = 1L; ; floor *= 2)
        {
            for (var i = 0; i < used; i++)
            {
                order[i] = i;
            }

            var leafWeights = new long[used];
            for (var i = 0; i < used; i++)
            {
                leafWeights[i] = Math.Max(histogram[symbols[i]], floor);
            }

            Array.Sort(order, (a, b) => leafWeights[a] != leafWeights[b] ? leafWeights[a].CompareTo(leafWeights[b]) : a.CompareTo(b));
            for (var i = 0; i < used; i++)
            {
                weights[i] = leafWeights[order[i]];
            }

            // 两队列法：叶子按权重有序，新建的内部节点权重单调不减，每次从两个队首取较小的两个合并
            var nextLeaf = 0;
            var nextInternal = used;
            for (var node = used; node < weights.Length; node++)
            {
                var first = TakeSmallest(weights, ref nextLeaf, used, ref nextInternal, node);
                var second = TakeSmallest(weights, ref nextLeaf, used, ref nextInternal, node);
                weights[node] = weights[first] + weights[second];
                parents[first] = node;
                parents[second] = node;
            }

            // 父节点总在子节点之后建立，倒序一遍就能由根推出每个节点的深度
            var root = weights.Length - 1;
            depths[root] = 0;
            var deepest = 0;
            for (var node = root - 1; node >= 0; node--)
            {
                depths[node] = depths[parents[node]] + 1;
                if (node < used)
                {
                    deepest = Math.Max(deepest, depths[node]);
                }
            }

            if (deepest <= maxLength)
            {
                for (var i = 0; i < used; i++)
                {
                    lengths[symbols[order[i]]] = (byte)depths[i];
                }

                return;
            }
        }
    }

    private static int TakeSmallest(long[] weights, ref int nextLeaf, int leafCount, ref int nextInternal, int created)
    {
        if (nextLeaf < leafCount && (nextInternal >= created || weights[nextLeaf] <= weights[nextInternal]))
        {
            return nextLeaf++;
        }

        return nextInternal++;
    }

    /// <summary>规范码（与 <see cref="Vp8LPrefixCode.Build"/> 同一规则），码字按位反转以便低位在前写出。</summary>
    private static void AssignCanonicalCodes(byte[] lengths, int[] codes)
    {
        Span<int> counts = stackalloc int[Vp8LPrefixCode.MaxCodeLength + 1];
        Span<int> nextCode = stackalloc int[Vp8LPrefixCode.MaxCodeLength + 1];
        counts.Clear();
        nextCode.Clear();
        foreach (var length in lengths)
        {
            counts[length]++;
        }

        counts[0] = 0;
        var code = 0;
        for (var length = 1; length <= Vp8LPrefixCode.MaxCodeLength; length++)
        {
            code = (code + counts[length - 1]) << 1;
            nextCode[length] = code;
        }

        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            int length = lengths[symbol];
            if (length == 0)
            {
                continue;
            }

            var value = nextCode[length]++;
            var reversed = 0;
            for (var i = 0; i < length; i++)
            {
                reversed = (reversed << 1) | (value & 1);
                value >>= 1;
            }

            codes[symbol] = reversed;
        }
    }
}
