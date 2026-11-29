namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// CCITT 传真解码：改进霍夫曼（Compression 2）、T.4 一维 / 二维（Compression 3）、T.6（Compression 4）。
/// </summary>
/// <remarks>
/// <para>
/// 输出是每像素 1 位、高位在前的行，每行 <c>rowBytes</c> 字节；传真意义上的黑色写 1、白色写 0（与 libtiff 一致），
/// 这些位是什么颜色由 PhotometricInterpretation 决定，和不压缩的二值图一样解释。
/// </para>
/// <para>
/// 每一行先解成「颜色变化的位置」列表（T.4 / T.6 的 changing elements），再一次性画进输出行。
/// 这正是 2026 年那批 ImageSharp 公告（GHSA-v76p-62qx-wwq2、GHSA-jj3q-cwqj-842r）出事的地方，这里的对策：
/// </para>
/// <list type="bullet">
/// <item><b>行宽就是被解码的条带或分块的宽度</b>（构造参数），不是图像宽度：分块图按分块宽度解，
/// 缓冲区也按分块宽度分配，两者永远一致。</item>
/// <item>每个游程在累加时就与这一行剩下的宽度比较（累加值截到剩余宽度 + 1）：组合码一个接一个地累加
/// （「1728 + 1728 + …」）也不会形成一个巨大的游程，越过行宽的游程不会被画出来。</item>
/// <item>二维模式算出的 a1 必须落在 [a0, 行宽] 之内才会被记下；变化位置严格递增（相同位置的两次变化互相抵消，
/// 只有行尾收尾可能多出一项），所以每行的变化列表不超过行宽 + 1 项，数组按行宽 + 4 分配即够。</item>
/// <item>画像素只在 [0, 行宽) 之内画，行缓冲区的大小由行宽算出。</item>
/// <item>行数由条带 / 分块的高度决定，数据多出来的行不读；数据提前结束时剩下的行保持白色。</item>
/// <item>每个码至少消耗一位输入，任何一行都不会在不前进的情况下循环；
/// 输入的长度又由调用方按这一段的像素数截断（<see cref="TiffSegmentDecoder.MaxInput"/>），
/// 所以长度为 0 的游程、原地不动的垂直模式、找不到 EOL 的垃圾数据，总工作量都与像素数成正比。</item>
/// </list>
/// <para>
/// <b>损坏的行不让整张图失败</b>，与 libtiff / ImageMagick / Pillow 一致（它们报「Line length mismatch」后继续）：
/// 越过行宽的游程与 a1 被丢掉、这一行剩下的部分留白（<see cref="CcittRowEnd.LineTooLong"/>，与 libtiff 的处理逐像素相同）；
/// 无效的码字让这一行剩下的部分留白，然后按 <see cref="CcittRowEnd.Damaged"/> 的规则继续。真实的传真件里常有这样的行，整页拒绝会让读码等用途全部落空。
/// 内存安全不依赖于数据是否合法：以上的截断就是边界检查本身。
/// </para>
/// <para>
/// 一个实例在一次解码里复用两条变化列表，不跨线程共享。
/// </para>
/// </remarks>
internal sealed class CcittDecoder
{
    /// <summary>变化列表末尾的哨兵个数：找 b1、b2 时最多越过末尾两项。</summary>
    private const int Sentinels = 3;

    /// <summary>变化列表的容量：严格递增的位置最多行宽个，行尾收尾时最多再多一个（见 <see cref="CloseRow"/>），再加哨兵。</summary>
    private const int ExtraCapacity = 1 + Sentinels;

    private readonly int _width;
    private int[] _reference;
    private int[] _current;
    private int _referenceCount;
    private int _currentCount;

    /// <summary>
    /// 为一种行宽新建解码器。
    /// </summary>
    /// <param name="width">被解码的条带或分块的行宽（像素）。</param>
    public CcittDecoder(int width)
    {
        Check.GreaterThan(width, 0);

        _width = width;
        _reference = new int[width + ExtraCapacity];
        _current = new int[width + ExtraCapacity];
    }

    /// <summary>
    /// 解码一个条带 / 分块。
    /// </summary>
    /// <param name="compression">CCITT 的哪一种。</param>
    /// <param name="twoDimensional">T.4 是否允许二维编码的行（T4Options 位 0）。</param>
    /// <param name="input">压缩数据。</param>
    /// <param name="output">已清零的输出，<paramref name="rows"/> × <paramref name="rowBytes"/> 字节。</param>
    /// <param name="rows">行数（条带 / 分块的高度）。</param>
    /// <param name="rowBytes">每行字节数，等于 ceil(行宽 / 8)。</param>
    /// <param name="cancellationToken">取消令牌，逐行检查。</param>
    public void Decode(TiffCompression compression, bool twoDimensional, ReadOnlySpan<byte> input, Span<byte> output, int rows, int rowBytes, CancellationToken cancellationToken)
    {
        var reader = new CcittBitReader(input);
        ResetReference();

        for (var row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var end = compression switch
            {
                TiffCompression.CcittRle => DecodeModifiedHuffmanRow(ref reader),
                TiffCompression.CcittT4 => DecodeT4Row(ref reader, twoDimensional),
                _ => Decode2DRow(ref reader)
            };

            Render(output.Slice(row * rowBytes, rowBytes));
            (_reference, _current) = (_current, _reference);
            _referenceCount = _currentCount;
            SetSentinels(_reference, _referenceCount);

            // T.6 没有逐行的 EOL：行中出现的 EOL 只能是块结束标记（EOFB），其后没有数据。
            if (end == CcittRowEnd.EndOfData || (end == CcittRowEnd.EndOfLine && compression == TiffCompression.CcittT6))
            {
                return;
            }
        }
    }

    /// <summary>改进霍夫曼：一维编码，没有 EOL，每行结束后对齐到字节边界。</summary>
    private CcittRowEnd DecodeModifiedHuffmanRow(ref CcittBitReader reader)
    {
        var end = Decode1DRow(ref reader);
        if (end == CcittRowEnd.EndOfLine && !SkipEol(ref reader))
        {
            return CcittRowEnd.EndOfData;
        }

        // 无效码字不消耗位：至少越过一位再对齐，下一行从下一个字节边界开始，不会在原地反复失败。
        if (end == CcittRowEnd.Damaged && !reader.IsAtEnd)
        {
            reader.Skip(1);
        }

        reader.AlignToByte();
        return end;
    }

    /// <summary>
    /// T.4：每行以 EOL 开头（可带填充位）。与 libtiff 一样，行首向前搜索 EOL、跳过其间的任何位；
    /// 二维模式下 EOL 之后的一位标明这一行是一维（1）还是二维（0）编码。
    /// </summary>
    private CcittRowEnd DecodeT4Row(ref CcittBitReader reader, bool twoDimensional)
    {
        if (!SyncToEol(ref reader))
        {
            _currentCount = 0;
            return CcittRowEnd.EndOfData;
        }

        if (!twoDimensional)
        {
            return Decode1DRow(ref reader);
        }

        if (reader.IsAtEnd)
        {
            _currentCount = 0;
            return CcittRowEnd.EndOfData;
        }

        var oneDimensional = reader.Peek(1) == 1;
        reader.Skip(1);
        return oneDimensional ? Decode1DRow(ref reader) : Decode2DRow(ref reader);
    }

    /// <summary>一维编码的一行：白、黑游程交替，从白色开始。</summary>
    private CcittRowEnd Decode1DRow(ref CcittBitReader reader)
    {
        _currentCount = 0;
        var a0 = 0;
        var color = 0;
        while (a0 < _width)
        {
            var end = ReadRun(ref reader, color, a0, out var run);
            if (end == CcittRowEnd.Complete && run > _width - a0)
            {
                end = CcittRowEnd.LineTooLong;
            }

            if (end != CcittRowEnd.Complete)
            {
                CloseRow(a0);
                return end;
            }

            a0 += run;
            AddChange(a0);
            color ^= 1;
        }

        return CcittRowEnd.Complete;
    }

    /// <summary>
    /// 二维编码的一行（T.4 第 4.2 节，T.6 第 2.2 节）：以上一行（参考行）的变化位置为基准，
    /// 用通过、水平、垂直三种模式描述这一行的变化位置。
    /// </summary>
    private CcittRowEnd Decode2DRow(ref CcittBitReader reader)
    {
        _currentCount = 0;
        var a0 = -1; // 行首之前的假想白像素
        var color = 0;
        var hint = 0;

        while (a0 < _width)
        {
            if (reader.IsAtEnd)
            {
                CloseRow(a0);
                return CcittRowEnd.EndOfData;
            }

            var bits = reader.Peek(CcittCodeTables.ModeLookupBits);
            if (bits == 0)
            {
                CloseRow(a0);
                return reader.Peek(CcittCodeTables.EolZeroBits) == 0 ? CcittRowEnd.EndOfLine : CcittRowEnd.Damaged;
            }

            var entry = CcittCodeTables.Modes[bits];
            var length = CcittCodeTables.ModeCodeLength(entry);
            if (length > reader.Remaining)
            {
                CloseRow(a0);
                return CcittRowEnd.EndOfData;
            }

            reader.Skip(length);
            var b1Index = FindB1(a0, color, ref hint);
            var b1 = _reference[b1Index];

            switch (CcittCodeTables.Mode(entry))
            {
                case CcittCodeTables.ModePass:
                    // 通过模式：a0 移到 b2，颜色不变，不产生变化。
                    a0 = _reference[b1Index + 1];
                    break;

                case CcittCodeTables.ModeHorizontal:
                    {
                        var end = DecodeHorizontal(ref reader, ref a0, color);
                        if (end != CcittRowEnd.Complete)
                        {
                            CloseRow(a0);
                            return end;
                        }

                        break;
                    }

                case CcittCodeTables.ModeVertical:
                    {
                        // a1 越过行尾：这一行长度不符，丢掉这个变化，剩下的部分留白（与 libtiff 一样）。
                        // a1 在 a0 左边：不可能的变化，libtiff 同样当作坏码。
                        var a1 = b1 + CcittCodeTables.ModeDelta(entry);
                        if (a1 > _width || a1 < Math.Max(a0, 0))
                        {
                            CloseRow(a0);
                            return a1 > _width ? CcittRowEnd.LineTooLong : CcittRowEnd.Damaged;
                        }

                        AddChange(a1);
                        a0 = a1;
                        color ^= 1;
                        break;
                    }

                default:
                    // 扩展码（非压缩模式）不支持：这一行剩下的部分留白。
                    CloseRow(a0);
                    return CcittRowEnd.Damaged;
            }
        }

        return CcittRowEnd.Complete;
    }

    /// <summary>
    /// 水平模式：当前颜色一个游程、相反颜色一个游程，都是一维码。
    /// 两个游程总是都读完（与 libtiff 一样，之后的行从同一个位置继续）；越过行宽的游程被丢掉。
    /// 中途结束时 <paramref name="a0"/> 停在最后一个落在行内的位置，供 <see cref="CloseRow"/> 收尾。
    /// </summary>
    private CcittRowEnd DecodeHorizontal(ref CcittBitReader reader, ref int a0, int color)
    {
        a0 = Math.Max(a0, 0);
        var end = ReadRun(ref reader, color, a0, out var first);
        if (end != CcittRowEnd.Complete)
        {
            return end;
        }

        var firstFits = first <= _width - a0;
        end = ReadRun(ref reader, color ^ 1, firstFits ? a0 + first : _width, out var second);
        if (!firstFits)
        {
            return end == CcittRowEnd.Complete ? CcittRowEnd.LineTooLong : end;
        }

        a0 += first;
        AddChange(a0);
        if (end != CcittRowEnd.Complete)
        {
            return end;
        }

        if (second > _width - a0)
        {
            return CcittRowEnd.LineTooLong;
        }

        a0 += second;
        AddChange(a0);
        return CcittRowEnd.Complete;
    }

    /// <summary>
    /// 一行提前结束时收尾：如果此刻处在一个黑色游程里（变化数为奇数），让它在 <paramref name="position"/> 结束，
    /// 这一行剩下没解出的部分保持白色，而不是被画成一直黑到行尾。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="AddChange"/> 不同，这里即使黑色游程长度为 0 也保留这一对变化：libtiff 收尾时同样补一个长度为 0 的黑色游程，
    /// 下一行按参考行解码时会用到它。这是行尾的最后一个变化，所以一行里最多多出一项（容量见 <see cref="ExtraCapacity"/>）。
    /// </remarks>
    private void CloseRow(int position)
    {
        if ((_currentCount & 1) == 1 && position < _width)
        {
            _current[_currentCount++] = Math.Max(position, 0);
        }
    }

    /// <summary>
    /// 读一个游程：若干组合码加一个终止码。每读一个码就把累计长度截到「这一行剩下的宽度 + 1」，
    /// 组合码的链再长也不会累积出一个巨大的游程（GHSA-jj3q-cwqj-842r）；
    /// 返回的长度大于剩下的宽度，表示这个游程越过了行尾，由调用方丢掉。
    /// </summary>
    /// <param name="reader">位读取器。</param>
    /// <param name="color">0 白，1 黑。</param>
    /// <param name="a0">游程的起点。</param>
    /// <param name="run">游程长度。</param>
    private CcittRowEnd ReadRun(ref CcittBitReader reader, int color, int a0, out int run)
    {
        var table = color == 0 ? CcittCodeTables.White : CcittCodeTables.Black;
        run = 0;

        while (true)
        {
            if (reader.IsAtEnd)
            {
                return CcittRowEnd.EndOfData;
            }

            var bits = reader.Peek(CcittCodeTables.RunLookupBits);
            if (bits >> (CcittCodeTables.RunLookupBits - CcittCodeTables.EolZeroBits) == 0)
            {
                return CcittRowEnd.EndOfLine;
            }

            var entry = table[bits];
            if (entry == 0)
            {
                return CcittRowEnd.Damaged;
            }

            var length = CcittCodeTables.RunCodeLength(entry);
            if (length > reader.Remaining)
            {
                return CcittRowEnd.EndOfData;
            }

            reader.Skip(length);

            // 截到「剩下的宽度 + 1」：既能让调用方看出越过了行宽，累加值也不会溢出。
            run = Math.Min(run + CcittCodeTables.RunLength(entry), _width - a0 + 1);

            if (CcittCodeTables.RunKind(entry) == CcittCodeTables.KindTerminating)
            {
                return CcittRowEnd.Complete;
            }
        }
    }

    /// <summary>
    /// 参考行上 a0 右边第一个、颜色与 a0 相反的变化位置 b1 的下标（偶数下标是白变黑，奇数是黑变白）。
    /// </summary>
    /// <remarks>
    /// 从上次的位置往回退三项再找：a0 每步只增不减，垂直模式最多让 a1 落在 b1 左边 3 个像素，
    /// 而参考行的变化位置除行尾收尾的一对外严格递增，退三项足以覆盖；每步的额外工作是常数，一行的总工作量与这一行的码数成正比。
    /// </remarks>
    private int FindB1(int a0, int color, ref int hint)
    {
        var i = Math.Max(0, hint - 3);
        while (i < _referenceCount && _reference[i] <= a0)
        {
            i++;
        }

        if ((i & 1) != color)
        {
            i++;
        }

        hint = i;
        return i;
    }

    /// <summary>
    /// 记下一个变化位置。行尾（位置 = 行宽）不记；与上一个位置相同就把两者一起去掉
    /// （长度为 0 的游程），这样列表严格递增、长度不超过行宽。
    /// </summary>
    private void AddChange(int position)
    {
        if (position >= _width)
        {
            return;
        }

        if (_currentCount > 0 && _current[_currentCount - 1] == position)
        {
            _currentCount--;
            return;
        }

        _current[_currentCount++] = position;
    }

    /// <summary>把当前行的黑色区间（变化列表里成对的 [白变黑, 黑变白)）画成 1 位。</summary>
    private void Render(Span<byte> row)
    {
        for (var k = 0; k < _currentCount; k += 2)
        {
            var start = _current[k];
            var end = k + 1 < _currentCount ? _current[k + 1] : _width;
            SetBits(row, start, end);
        }
    }

    /// <summary>把 [start, end) 的位置 1（高位在前）。</summary>
    private static void SetBits(Span<byte> row, int start, int end)
    {
        if (start >= end)
        {
            return;
        }

        var first = start >> 3;
        var last = (end - 1) >> 3;
        var firstMask = (byte)(0xFF >> (start & 7));
        var lastMask = (byte)(0xFF << (7 - ((end - 1) & 7)));

        if (first == last)
        {
            row[first] |= (byte)(firstMask & lastMask);
            return;
        }

        row[first] |= firstMask;
        row.Slice(first + 1, last - first - 1).Fill(0xFF);
        row[last] |= lastMask;
    }

    /// <summary>
    /// 跳过一个 EOL：连续的 0（填充位与 EOL 自己的 11 个 0）加一个 1。数据里没有 1 了返回 false。
    /// </summary>
    private static bool SkipEol(ref CcittBitReader reader)
    {
        while (!reader.IsAtEnd && reader.Peek(1) == 0)
        {
            reader.Skip(1);
        }

        if (reader.IsAtEnd)
        {
            return false;
        }

        reader.Skip(1);
        return true;
    }

    /// <summary>
    /// 向前找下一个 EOL（至少 11 个 0 再加一个 1）并越过它；之前不构成 EOL 的位跳过。
    /// 看 11 位的窗口：里面最后一个 1 之前的位置都不可能是 EOL 的开头，一次越过到那个 1 之后。
    /// 每一步至少消耗一位，循环次数不超过剩余位数。找不到返回 false。
    /// </summary>
    private static bool SyncToEol(ref CcittBitReader reader)
    {
        while (true)
        {
            if (reader.Remaining <= CcittCodeTables.EolZeroBits)
            {
                return false;
            }

            var window = reader.Peek(CcittCodeTables.EolZeroBits);
            if (window == 0)
            {
                return SkipEol(ref reader);
            }

            reader.Skip(CcittCodeTables.EolZeroBits - BitOperations.TrailingZeroCount(window));
        }
    }

    /// <summary>新条带 / 分块的第一行以一条全白的假想行为参考行。</summary>
    private void ResetReference()
    {
        _referenceCount = 0;
        SetSentinels(_reference, 0);
    }

    private void SetSentinels(int[] changes, int count)
    {
        for (var i = 0; i < Sentinels; i++)
        {
            changes[count + i] = _width;
        }
    }
}
