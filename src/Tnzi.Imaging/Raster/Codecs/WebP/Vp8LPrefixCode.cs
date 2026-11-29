namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一个规范前缀码（Huffman 码，RFC 9649 第 3.7 节）的解码表：一级表按低 8 位直接查，更长的码走二级表。
/// </summary>
/// <remarks>
/// <para>
/// ★ 建表之前先按 Kraft 不等式校验码长：码树必须<b>恰好完整</b>（Σ 2^-len == 1）。
/// 超额（over-subscribed）的码长会让两个符号争同一个表项，不完整的码长会留下没有符号的表项；
/// 前者在别的实现里是越界写的根源（CVE-2023-4863 就是 WebP 无损码表的大小算错），后者让解码读到垃圾。
/// 这里两种都拒绝，于是建表时每一个表项恰好被填一次，表的大小只取决于已经校验过的码长。
/// </para>
/// <para>
/// 唯一的例外是只有一个符号的码（规范第 3.7.2.1 节明确允许）：它不消耗任何位。
/// </para>
/// <para>
/// 表项编码：叶子 = <c>(符号 &lt;&lt; 8) | 码长</c>（码长 1..15）；指向二级表的一级表项 =
/// <c>(偏移 &lt;&lt; 8) | (二级位数 &lt;&lt; 4)</c>，低 4 位为 0 以示区别。
/// </para>
/// </remarks>
internal sealed class Vp8LPrefixCode
{
    /// <summary>最长码长（RFC 9649 第 3.7.2.1.2 节：码长取值 1..15）。</summary>
    public const int MaxCodeLength = 15;

    /// <summary>一级表最多覆盖的位数。</summary>
    private const int MaxRootBits = 8;

    private const int LengthMask = 0xF;

    private readonly int[] _table;
    private readonly int _rootBits;
    private readonly int _singleSymbol;

    private Vp8LPrefixCode(int[] table, int rootBits, int singleSymbol)
    {
        _table = table;
        _rootBits = rootBits;
        _singleSymbol = singleSymbol;
    }

    /// <summary>解码表的表项数（调用方据此累计码表内存，见 <see cref="Vp8LDecoder"/> 的码表预算）。</summary>
    public int TableSize => _table.Length;

    /// <summary>
    /// 校验一组码长构成一棵完整的码树（或者只有一个符号），返回非零码长的个数。
    /// </summary>
    /// <param name="codeLengths">每个符号的码长，0 表示不用。</param>
    /// <exception cref="InvalidImageContentException">码长为空、超额或不完整，或者超出 <see cref="MaxCodeLength"/>。</exception>
    public static int Validate(ReadOnlySpan<byte> codeLengths)
    {
        Span<int> counts = stackalloc int[MaxCodeLength + 1];
        return CountAndValidate(codeLengths, counts);
    }

    /// <summary>
    /// 由码长建解码表（先做 <see cref="Validate"/> 的全部校验）。
    /// </summary>
    /// <param name="codeLengths">每个符号的码长，0 表示不用；下标即符号。</param>
    /// <exception cref="InvalidImageContentException">码长不构成合法的前缀码。</exception>
    public static Vp8LPrefixCode Build(ReadOnlySpan<byte> codeLengths)
    {
        Span<int> counts = stackalloc int[MaxCodeLength + 1];
        var used = CountAndValidate(codeLengths, counts);

        if (used == 1)
        {
            return new Vp8LPrefixCode([], 0, codeLengths.IndexOfAnyExcept((byte)0));
        }

        var maxLength = MaxCodeLength;
        while (counts[maxLength] == 0)
        {
            maxLength--;
        }

        var rootBits = Math.Min(MaxRootBits, maxLength);
        var rootSize = 1 << rootBits;
        var rootMask = rootSize - 1;

        // 规范码：同码长内按符号升序，码长之间依次左移（RFC 9649 第 3.7.1 节所说的 canonical prefix code）
        Span<int> nextCode = stackalloc int[MaxCodeLength + 2];
        nextCode.Clear();
        var code = 0;
        for (var length = 1; length <= MaxCodeLength; length++)
        {
            code = (code + counts[length - 1]) << 1;
            nextCode[length] = code;
        }

        // 码流低位在前，所以表下标是位反转后的码
        var reversed = new int[codeLengths.Length];
        Span<int> subBits = stackalloc int[1 << MaxRootBits];
        subBits.Clear();
        for (var symbol = 0; symbol < codeLengths.Length; symbol++)
        {
            int length = codeLengths[symbol];
            if (length == 0)
            {
                continue;
            }

            reversed[symbol] = ReverseBits(nextCode[length]++, length);
            if (length > rootBits)
            {
                var prefix = reversed[symbol] & rootMask;
                subBits[prefix] = Math.Max(subBits[prefix], length - rootBits);
            }
        }

        // 二级表依次排在一级表后面，大小只由已校验的码长决定
        var table = AllocateTable(rootSize, subBits[..rootSize]);

        for (var symbol = 0; symbol < codeLengths.Length; symbol++)
        {
            int length = codeLengths[symbol];
            if (length == 0)
            {
                continue;
            }

            var leaf = (symbol << 8) | length;
            if (length <= rootBits)
            {
                for (var i = reversed[symbol]; i < rootSize; i += 1 << length)
                {
                    table[i] = leaf;
                }

                continue;
            }

            var pointer = table[reversed[symbol] & rootMask];
            var offset = pointer >> 8;
            var bits = (pointer >> 4) & LengthMask;
            for (var i = reversed[symbol] >> rootBits; i < 1 << bits; i += 1 << (length - rootBits))
            {
                table[offset + i] = leaf;
            }
        }

        return new Vp8LPrefixCode(table, rootBits, -1);
    }

    /// <summary>
    /// 读一个符号。
    /// </summary>
    /// <exception cref="InvalidImageContentException">码流在这个符号之前就结束了。</exception>
    public int ReadSymbol(ref Vp8LBitReader reader)
    {
        if (_singleSymbol >= 0)
        {
            return _singleSymbol;
        }

        var bits = reader.PeekBits();
        var entry = _table[bits & ((1u << _rootBits) - 1)];
        if ((entry & LengthMask) == 0)
        {
            var subBits = (entry >> 4) & LengthMask;
            entry = _table[(entry >> 8) + (int)((bits >> _rootBits) & ((1u << subBits) - 1))];
        }

        reader.Skip(entry & LengthMask);
        return entry >> 8;
    }

    private static int[] AllocateTable(int rootSize, Span<int> subBits)
    {
        var size = rootSize;
        for (var prefix = 0; prefix < rootSize; prefix++)
        {
            if (subBits[prefix] > 0)
            {
                size += 1 << subBits[prefix];
            }
        }

        var table = new int[size];
        var offset = rootSize;
        for (var prefix = 0; prefix < rootSize; prefix++)
        {
            if (subBits[prefix] > 0)
            {
                table[prefix] = (offset << 8) | (subBits[prefix] << 4);
                offset += 1 << subBits[prefix];
            }
        }

        return table;
    }

    private static int CountAndValidate(ReadOnlySpan<byte> codeLengths, Span<int> counts)
    {
        counts.Clear();
        var used = 0;
        foreach (var length in codeLengths)
        {
            if (length > MaxCodeLength)
            {
                throw new InvalidImageContentException($"A WebP lossless prefix code uses a code length of {length}.");
            }

            if (length != 0)
            {
                counts[length]++;
                used++;
            }
        }

        if (used == 0)
        {
            throw new InvalidImageContentException("A WebP lossless prefix code has no symbols.");
        }

        if (used == 1)
        {
            return used;
        }

        // Kraft：从根开始每深一层可用码字翻倍，减去这一层用掉的；任何一层变负 = 超额，最后不为零 = 不完整
        var available = 1L;
        for (var length = 1; length <= MaxCodeLength; length++)
        {
            available = (available << 1) - counts[length];
            if (available < 0)
            {
                throw new InvalidImageContentException("A WebP lossless prefix code is over-subscribed.");
            }
        }

        if (available != 0)
        {
            throw new InvalidImageContentException("A WebP lossless prefix code is incomplete.");
        }

        return used;
    }

    private static int ReverseBits(int value, int length)
    {
        var result = 0;
        for (var i = 0; i < length; i++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
        }

        return result;
    }
}
