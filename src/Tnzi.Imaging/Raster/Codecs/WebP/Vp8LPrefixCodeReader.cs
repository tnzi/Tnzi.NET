namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 从码流读出一个前缀码的码长（RFC 9649 第 3.7.2.1 节：简单码长码与普通码长码两种写法）。
/// </summary>
internal static class Vp8LPrefixCodeReader
{
    /// <summary>码长码的符号数（第 3.7.2.1.2 节 kCodeLengthCodes）。</summary>
    public const int CodeLengthCodeCount = 19;

    /// <summary>码长码符号 16：重复上一个非零码长。</summary>
    public const int RepeatPreviousCode = 16;

    /// <summary>码长码符号 17：短串零。</summary>
    public const int RepeatZeroShortCode = 17;

    /// <summary>码长码符号 18：长串零。</summary>
    public const int RepeatZeroLongCode = 18;

    /// <summary>符号 16 之前没有出现过非零码长时重复的值（第 3.7.2.1.2 节）。</summary>
    public const int DefaultRepeatedLength = 8;

    /// <summary>普通码长码里码长码自身码长的写入顺序（第 3.7.2.1.2 节 kCodeLengthCodeOrder）。</summary>
    public static ReadOnlySpan<byte> CodeLengthCodeOrder => [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    /// <summary>
    /// 读一个前缀码的码长到 <paramref name="codeLengths"/>（长度即字母表大小；先清零）。
    /// </summary>
    /// <param name="reader">位读取器。</param>
    /// <param name="codeLengths">输出：每个符号的码长。</param>
    /// <exception cref="InvalidImageContentException">码长码非法、重复越过字母表末尾、max_symbol 超出字母表。</exception>
    public static void ReadCodeLengths(ref Vp8LBitReader reader, Span<byte> codeLengths)
    {
        codeLengths.Clear();
        var alphabetSize = codeLengths.Length;

        if (reader.ReadBits(1) == 1)
        {
            ReadSimpleCodeLengths(ref reader, codeLengths);
            return;
        }

        Span<byte> codeLengthCodeLengths = stackalloc byte[CodeLengthCodeCount];
        codeLengthCodeLengths.Clear();
        var count = 4 + (int)reader.ReadBits(4);
        for (var i = 0; i < count; i++)
        {
            codeLengthCodeLengths[CodeLengthCodeOrder[i]] = (byte)reader.ReadBits(3);
        }

        var codeLengthCode = Vp8LPrefixCode.Build(codeLengthCodeLengths);

        // max_symbol 数的是读入的码长码符号个数（重复符号也算一个），与 libwebp 的解释一致
        var maxSymbol = alphabetSize;
        if (reader.ReadBits(1) == 1)
        {
            var lengthBits = 2 + (2 * (int)reader.ReadBits(3));
            maxSymbol = 2 + (int)reader.ReadBits(lengthBits);
            if (maxSymbol > alphabetSize)
            {
                throw new InvalidImageContentException($"A WebP lossless prefix code declares {maxSymbol} code lengths for an alphabet of {alphabetSize}.");
            }
        }

        var symbol = 0;
        var previous = DefaultRepeatedLength;
        while (symbol < alphabetSize && maxSymbol > 0)
        {
            maxSymbol--;
            var codeLength = codeLengthCode.ReadSymbol(ref reader);
            if (codeLength < RepeatPreviousCode)
            {
                codeLengths[symbol++] = (byte)codeLength;
                if (codeLength != 0)
                {
                    previous = codeLength;
                }

                continue;
            }

            var (extraBits, offset, value) = codeLength switch
            {
                RepeatPreviousCode => (2, 3, previous),
                RepeatZeroShortCode => (3, 3, 0),
                _ => (7, 11, 0),
            };

            // ★ 重复次数来自码流：越过字母表末尾就是越界写，必须在填之前拦下
            var repeat = offset + (int)reader.ReadBits(extraBits);
            if (repeat > alphabetSize - symbol)
            {
                throw new InvalidImageContentException("A WebP lossless prefix code repeats a code length past the end of its alphabet.");
            }

            codeLengths.Slice(symbol, repeat).Fill((byte)value);
            symbol += repeat;
        }
    }

    /// <summary>
    /// 简单码长码：一或两个符号，码长都是 1。
    /// </summary>
    /// <remarks>
    /// 符号值可达 255，而距离码的字母表只有 40：超出字母表的符号被忽略（与 libwebp 一致，
    /// 它只按字母表大小建表）。忽略之后一个符号都不剩时，<see cref="Vp8LPrefixCode.Build"/> 会把它当空码拒绝。
    /// </remarks>
    private static void ReadSimpleCodeLengths(ref Vp8LBitReader reader, Span<byte> codeLengths)
    {
        var symbols = (int)reader.ReadBits(1) + 1;
        var firstIsEightBits = reader.ReadBits(1) == 1;
        var first = (int)reader.ReadBits(firstIsEightBits ? 8 : 1);
        if (first < codeLengths.Length)
        {
            codeLengths[first] = 1;
        }

        if (symbols == 2)
        {
            var second = (int)reader.ReadBits(8);
            if (second < codeLengths.Length)
            {
                codeLengths[second] = 1;
            }
        }
    }
}
