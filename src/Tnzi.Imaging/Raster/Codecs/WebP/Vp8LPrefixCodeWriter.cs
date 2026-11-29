namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 把一个前缀码的码长写进码流（RFC 9649 第 3.7.2.1 节），是 <see cref="Vp8LPrefixCodeReader"/> 的逆过程。
/// </summary>
internal static class Vp8LPrefixCodeWriter
{
    /// <summary>码长码的最长码长（码长码的码长用 3 位写）。</summary>
    private const int MaxCodeLengthCodeLength = 7;

    /// <summary>
    /// 写一个码：一两个 8 位以内的符号用简单码长码，其余用普通码长码（游程编码的码长 + 码长码）。
    /// </summary>
    public static void Write(Vp8LBitWriter writer, Vp8LHuffmanCode code)
    {
        var lengths = code.Lengths;
        Span<int> symbols = stackalloc int[2];
        var count = 0;
        for (var i = 0; i < lengths.Length && count <= 2; i++)
        {
            if (lengths[i] != 0)
            {
                if (count < 2)
                {
                    symbols[count] = i;
                }

                count++;
            }
        }

        if (count == 0)
        {
            // 空码写成「只有符号 0」的简单码（规范第 3.7.2.1.1 节的说明），数据里从不用到它
            WriteSimple(writer, [0]);
            return;
        }

        if (count <= 2 && symbols[count - 1] < Vp8LDecoder.LiteralAlphabetSize)
        {
            WriteSimple(writer, symbols[..count]);
            return;
        }

        WriteNormal(writer, lengths);
    }

    private static void WriteSimple(Vp8LBitWriter writer, ReadOnlySpan<int> symbols)
    {
        writer.WriteBits(1, 1);
        writer.WriteBits((uint)(symbols.Length - 1), 1);
        if (symbols[0] <= 1)
        {
            writer.WriteBits(0, 1);
            writer.WriteBits((uint)symbols[0], 1);
        }
        else
        {
            writer.WriteBits(1, 1);
            writer.WriteBits((uint)symbols[0], 8);
        }

        if (symbols.Length == 2)
        {
            writer.WriteBits((uint)symbols[1], 8);
        }
    }

    private static void WriteNormal(Vp8LBitWriter writer, byte[] lengths)
    {
        var used = lengths.Length;
        while (lengths[used - 1] == 0)
        {
            used--;
        }

        // max_symbol 至少是 2；记号不足两个时（实际只在退化输入上可能）改为写满整个字母表
        var tokens = RunLengthEncode(lengths.AsSpan(0, used));
        var trimmed = tokens.Count >= 2;
        if (!trimmed)
        {
            tokens = RunLengthEncode(lengths);
        }

        var histogram = new long[Vp8LPrefixCodeReader.CodeLengthCodeCount];
        foreach (var (symbol, _) in tokens)
        {
            histogram[symbol]++;
        }

        var codeLengthCode = Vp8LHuffmanCode.FromHistogram(histogram, MaxCodeLengthCodeLength);

        var order = Vp8LPrefixCodeReader.CodeLengthCodeOrder;
        var written = order.Length;
        while (written > 4 && codeLengthCode.Lengths[order[written - 1]] == 0)
        {
            written--;
        }

        writer.WriteBits(0, 1);
        writer.WriteBits((uint)(written - 4), 4);
        for (var i = 0; i < written; i++)
        {
            writer.WriteBits(codeLengthCode.Lengths[order[i]], 3);
        }

        // max_symbol = 游程记号的个数，省掉末尾的零
        writer.WriteBits(trimmed ? 1u : 0u, 1);
        if (trimmed)
        {
            var extra = tokens.Count - 2;
            var group = 0;
            while (extra >= 1 << (2 + (2 * group)))
            {
                group++;
            }

            writer.WriteBits((uint)group, 3);
            writer.WriteBits((uint)extra, 2 + (2 * group));
        }

        foreach (var (symbol, repeat) in tokens)
        {
            codeLengthCode.WriteSymbol(writer, symbol);
            switch (symbol)
            {
                case Vp8LPrefixCodeReader.RepeatPreviousCode:
                    writer.WriteBits((uint)(repeat - 3), 2);
                    break;
                case Vp8LPrefixCodeReader.RepeatZeroShortCode:
                    writer.WriteBits((uint)(repeat - 3), 3);
                    break;
                case Vp8LPrefixCodeReader.RepeatZeroLongCode:
                    writer.WriteBits((uint)(repeat - 11), 7);
                    break;
            }
        }
    }

    /// <summary>
    /// 码长的游程编码：零串用 17（3..10）/ 18（11..138），非零值先写一次字面量再用 16 重复（3..6）。
    /// </summary>
    private static List<(int Symbol, int Repeat)> RunLengthEncode(ReadOnlySpan<byte> lengths)
    {
        var tokens = new List<(int Symbol, int Repeat)>();
        var i = 0;
        while (i < lengths.Length)
        {
            var value = lengths[i];
            var run = 1;
            while (i + run < lengths.Length && lengths[i + run] == value)
            {
                run++;
            }

            i += run;
            if (value == 0)
            {
                while (run >= 11)
                {
                    var take = Math.Min(run, 138);
                    tokens.Add((Vp8LPrefixCodeReader.RepeatZeroLongCode, take));
                    run -= take;
                }

                if (run >= 3)
                {
                    tokens.Add((Vp8LPrefixCodeReader.RepeatZeroShortCode, run));
                    run = 0;
                }
            }
            else
            {
                tokens.Add((value, 1));
                run--;
                while (run >= 3)
                {
                    var take = Math.Min(run, 6);
                    tokens.Add((Vp8LPrefixCodeReader.RepeatPreviousCode, take));
                    run -= take;
                }
            }

            for (; run > 0; run--)
            {
                tokens.Add((value, 1));
            }
        }

        return tokens;
    }
}
