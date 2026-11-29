namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 解码用的 Huffman 表：由 DHT 段的码长计数与符号表构造（ITU-T T.81 附录 C 与 F.2.2.3）。
/// </summary>
/// <remarks>
/// <para>
/// 查找分两级：码长不超过 <see cref="LookaheadBits"/> 的码字由一张按前缀直接索引的表一次查出；
/// 更长的码字按码长逐级与每个码长的最大码字比较（F.2.2.3 的 MAXCODE / VALPTR 方案）。
/// </para>
/// <para>
/// 构造时校验三件事，任何一条不满足都是损坏的文件：符号总数不超过 256（计数之和放不进 DHT 段允许的符号表）；
/// 码字构成合法的规范前缀码（每个码长分配完之后，下一个码字仍放得进这个码长，也就排除了全 1 的保留码字，C.2）；
/// DC 表的符号是差值的位数，不超过 15。前两条不校验时，符号下标会越过符号表，或者两个码字互为前缀而解码结果取决于实现细节；
/// 第三条不校验时，一个差值要读的位数超过位读取器一次能提供的位数。
/// </para>
/// </remarks>
internal sealed class JpegHuffmanTable
{
    /// <summary>一级查找表覆盖的码长（位）。</summary>
    public const int LookaheadBits = 9;

    /// <summary>Huffman 码字的最大长度（C.2：BITS 列表覆盖 1-16 位）。</summary>
    public const int MaxCodeLength = 16;

    /// <summary>一张表最多的符号数（一个字节能表示的全部符号）。</summary>
    public const int MaxSymbols = 256;

    /// <summary>DC 表符号（差值位数）的上限：8 位精度实际只用到 11，按常见解码器的口径放宽到 15。</summary>
    public const int MaxDcSymbol = 15;

    private const int LookaheadSize = 1 << LookaheadBits;

    /// <summary>一级表项：高 8 位是码长、低 8 位是符号；0 表示前缀不足以确定码字。</summary>
    private readonly ushort[] _lookahead = new ushort[LookaheadSize];

    /// <summary>每个码长的最大码字（没有这个长度的码字时为 -1），下标 1-16。</summary>
    private readonly int[] _maxCode = new int[MaxCodeLength + 1];

    /// <summary>每个码长：符号下标 = 码字 + 偏移。</summary>
    private readonly int[] _valueOffset = new int[MaxCodeLength + 1];

    private readonly byte[] _values;

    private JpegHuffmanTable(byte[] values)
    {
        _values = values;
    }

    /// <summary>
    /// 由码长计数与符号构造并校验一张表。
    /// </summary>
    /// <param name="counts">16 个计数：码长为 1-16 的码字各有几个。</param>
    /// <param name="values">按码字顺序排列的符号，长度等于计数之和。</param>
    /// <param name="isDc">是不是 DC 表（符号是差值位数，要限制大小）。</param>
    /// <exception cref="InvalidImageContentException">表不合法。</exception>
    public static JpegHuffmanTable Create(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> values, bool isDc)
    {
        if (counts.Length != MaxCodeLength)
        {
            throw new InvalidImageContentException("A JPEG Huffman table must list 16 code length counts.");
        }

        var total = 0;
        foreach (var count in counts)
        {
            total += count;
        }

        // 计数之和超过 256 时符号表放不下；符号下标由计数推出，必须先挡在这里
        if (total > MaxSymbols || total != values.Length)
        {
            throw new InvalidImageContentException($"A JPEG Huffman table declares {total} symbols, more than the 256 allowed.");
        }

        if (isDc)
        {
            foreach (var symbol in values)
            {
                if (symbol > MaxDcSymbol)
                {
                    throw new InvalidImageContentException($"A JPEG DC Huffman table holds the symbol {symbol}; DC difference sizes stop at 15 bits.");
                }
            }
        }

        var table = new JpegHuffmanTable(values.ToArray());
        table.Build(counts);
        return table;
    }

    /// <summary>
    /// 按 C.2 生成规范码字并填两级查找表。
    /// </summary>
    private void Build(ReadOnlySpan<byte> counts)
    {
        var code = 0;
        var symbolIndex = 0;
        for (var length = 1; length <= MaxCodeLength; length++)
        {
            var count = counts[length - 1];
            _valueOffset[length] = symbolIndex - code;
            _maxCode[length] = count == 0 ? -1 : code + count - 1;

            for (var i = 0; i < count; i++)
            {
                // 码字必须放得进这个码长，且不能是全 1（C.2 保留不用）。在填查找表之前判，
                // 溢出的码字会让下面的填充越过查找表
                if (code >= (1 << length) - 1)
                {
                    throw new InvalidImageContentException("A JPEG Huffman table does not form a valid prefix code.");
                }

                if (length <= LookaheadBits)
                {
                    // 这个码字之后还剩 (LookaheadBits - length) 位可以是任意值，它们都解出同一个符号
                    var shift = LookaheadBits - length;
                    var first = code << shift;
                    var entry = (ushort)((length << 8) | _values[symbolIndex]);
                    _lookahead.AsSpan(first, 1 << shift).Fill(entry);
                }

                code++;
                symbolIndex++;
            }

            code <<= 1;
        }
    }

    /// <summary>
    /// 按位读取器当前的前 16 位解出一个符号，并消耗它的码长；码字不在表里时返回 -1。
    /// </summary>
    /// <param name="reader">位读取器。</param>
    public int Decode(ref JpegBitReader reader)
    {
        var peek = reader.PeekBits(MaxCodeLength);
        var entry = _lookahead[peek >> (MaxCodeLength - LookaheadBits)];
        if (entry != 0)
        {
            reader.SkipBits(entry >> 8);
            return entry & 0xFF;
        }

        for (var length = LookaheadBits + 1; length <= MaxCodeLength; length++)
        {
            var code = peek >> (MaxCodeLength - length);
            if (code <= _maxCode[length])
            {
                var index = code + _valueOffset[length];
                if ((uint)index >= (uint)_values.Length)
                {
                    return -1;
                }

                reader.SkipBits(length);
                return _values[index];
            }
        }

        return -1;
    }
}
