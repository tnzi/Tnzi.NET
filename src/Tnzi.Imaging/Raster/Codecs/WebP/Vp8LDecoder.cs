namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// WebP 无损（VP8L）码流解码器，按 RFC 9649 第 3 节实现：5 字节头、四种变换、前缀码、元前缀码（熵图像）、
/// 颜色缓存与 LZ77 回溯。
/// </summary>
/// <remarks>
/// <para>
/// 安全上的几条硬约束：
/// </para>
/// <list type="bullet">
/// <item>像素缓冲区只在 <see cref="ImageDecodeOptions.EnsureWithinLimit"/> 通过之后分配；变换子图、熵图像与调色板的尺寸
/// 全部由已校验的宽高推出（向上取整的除法），不读任何独立声明的长度。</item>
/// <item>每个前缀码在建表前校验为完整的码树（<see cref="Vp8LPrefixCode"/>）。</item>
/// <item>回溯距离必须落在已经解出的像素之内（否则是读未初始化或越界的内存），长度不能越过图像末尾
/// （越过即损坏，不截断：与 libwebp、ImageMagick、Pillow 对同一份输入给出同样的接受 / 拒绝结论）。</item>
/// <item>颜色缓存下标必须小于缓存大小；没有缓存就不存在缓存符号。</item>
/// <item>前缀码组的数量由熵图像决定，最多 65536 组：只为熵图像真正引用的组建表，
/// 并且码表的总表项数受一个与像素数成正比的预算约束，防止一个小文件靠堆砌码组换来几百 MB 的码表。</item>
/// <item>递归只有一层：主图的熵图像与变换子图本身不能再带熵图像或变换（由 <c>isMain</c> 参数保证）。</item>
/// </list>
/// </remarks>
internal static class Vp8LDecoder
{
    /// <summary>VP8L 头的签名字节（RFC 9649 第 3.4 节）。</summary>
    public const byte Signature = 0x2F;

    /// <summary>VP8L 头的长度：签名 1 字节 + 14 + 14 + 1 + 3 位。</summary>
    public const int HeaderLength = 5;

    /// <summary>VP8L 能表示的最大边长（14 位的「边长减一」）。</summary>
    public const int MaxDimension = 1 << 14;

    /// <summary>字面量通道的字母表大小。</summary>
    public const int LiteralAlphabetSize = 256;

    /// <summary>回溯长度前缀码的个数（RFC 9649 第 3.6.2.2 节）。</summary>
    public const int LengthPrefixCount = 24;

    /// <summary>回溯距离前缀码的个数。</summary>
    public const int DistanceAlphabetSize = 40;

    /// <summary>颜色缓存位数的上限（RFC 9649 第 3.6.2.3 节：1..11）。</summary>
    public const int MaxColorCacheBits = 11;

    /// <summary>前缀码组的上限：元前缀码是 16 位（RFC 9649 第 3.7.2.2 节）。</summary>
    private const int MaxPrefixCodeGroups = 1 << 16;

    /// <summary>
    /// 码表预算的固定部分（表项数）。实际预算 = 它 + 像素数，即最多 16 MB 加上与输出位图同量级的内存；
    /// libwebp 编码器产出的文件远低于这个数（它最多约 2600 个码组，每组不到 3000 项）。
    /// </summary>
    private const long BaseTableBudget = 1L << 22;

    private const int TransformBlockBitsBase = 2;
    private const int GreenCacheBase = LiteralAlphabetSize + LengthPrefixCount;

    /// <summary>
    /// 读 VP8L 头（<c>VP8L</c> 块的前 5 个字节）。
    /// </summary>
    /// <param name="payload">整个 <c>VP8L</c> 块的内容。</param>
    /// <exception cref="InvalidImageContentException">太短或签名不对。</exception>
    /// <exception cref="UnknownImageFormatException">版本号不是 0（规范要求当作错误；这是本包不认识的变体）。</exception>
    public static (int Width, int Height, bool AlphaIsUsed) ReadHeader(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < HeaderLength)
        {
            throw new InvalidImageContentException("The WebP lossless header is truncated.");
        }

        if (payload[0] != Signature)
        {
            throw new InvalidImageContentException("The WebP lossless bitstream does not start with its signature byte.");
        }

        var bits = BinaryPrimitives.ReadUInt32LittleEndian(payload[1..]);
        var width = (int)(bits & 0x3FFF) + 1;
        var height = (int)((bits >> 14) & 0x3FFF) + 1;
        var alphaIsUsed = ((bits >> 28) & 1) == 1;
        var version = bits >> 29;
        if (version != 0)
        {
            throw new UnknownImageFormatException($"WebP lossless bitstream version {version} is not supported.");
        }

        return (width, height, alphaIsUsed);
    }

    /// <summary>
    /// 解码一个 <c>VP8L</c> 块。
    /// </summary>
    /// <param name="payload">整个 <c>VP8L</c> 块的内容（含 5 字节头）。</param>
    /// <param name="options">解码选项（像素上限）。</param>
    /// <param name="cancellationToken">取消令牌，按行检查。</param>
    /// <param name="features">可选：记录码流特性（测试用）。</param>
    public static RasterImage Decode(ReadOnlySpan<byte> payload, ImageDecodeOptions options, CancellationToken cancellationToken, Vp8LFeatures? features = null)
    {
        var (width, height, _) = ReadHeader(payload);
        options.EnsureWithinLimit(width, height);

        var reader = new Vp8LBitReader(payload[HeaderLength..]);
        var argb = DecodeImageStream(ref reader, width, height, cancellationToken, features);

        var pixels = GC.AllocateUninitializedArray<Rgba32>(argb.Length);
        for (var i = 0; i < argb.Length; i++)
        {
            pixels[i] = Vp8LPixel.ToRgba(argb[i]);
        }

        return new RasterImage(width, height, pixels);
    }

    /// <summary>
    /// 解码一个不带头的图像流（RFC 9649 第 3.8.1 节的 <c>image-stream</c>：变换 + 空间编码的图像），
    /// 得到 ARGB 像素。ALPH 块的无损压缩也是这种流。
    /// </summary>
    /// <param name="reader">位读取器，停在流的开头。</param>
    /// <param name="width">图像宽度；调用方已经做过像素上限检查。</param>
    /// <param name="height">图像高度；调用方已经做过像素上限检查。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <param name="features">可选：记录码流特性。</param>
    public static uint[] DecodeImageStream(ref Vp8LBitReader reader, int width, int height, CancellationToken cancellationToken, Vp8LFeatures? features = null)
    {
        var tableBudget = BaseTableBudget + ((long)width * height);
        var transforms = new List<Vp8LTransform>(4);
        var seen = 0;
        var codedWidth = width;

        while (reader.ReadBits(1) == 1)
        {
            var type = (Vp8LTransformType)reader.ReadBits(2);

            // ★ 每种变换至多一次（RFC 9649 第 3.5 节）：也就把变换个数、因而子图个数限制在 4 以内
            if ((seen & (1 << (int)type)) != 0)
            {
                throw new InvalidImageContentException($"The WebP lossless bitstream uses the {type} transform twice.");
            }

            seen |= 1 << (int)type;
            features?.Transforms.Add(type);

            switch (type)
            {
                case Vp8LTransformType.Predictor:
                case Vp8LTransformType.Color:
                {
                    var bits = (int)reader.ReadBits(3) + TransformBlockBitsBase;
                    var data = DecodeEntropyCodedImage(ref reader, DivideRoundUp(codedWidth, bits), DivideRoundUp(height, bits), false, ref tableBudget, cancellationToken, null);
                    transforms.Add(new Vp8LTransform(type, codedWidth, bits, data));
                    break;
                }

                case Vp8LTransformType.SubtractGreen:
                    transforms.Add(new Vp8LTransform(type, codedWidth, 0, []));
                    break;

                default:
                {
                    var tableSize = (int)reader.ReadBits(8) + 1;
                    var table = DecodeEntropyCodedImage(ref reader, tableSize, 1, false, ref tableBudget, cancellationToken, null);
                    var bits = Vp8LInverseTransforms.PackingBits(tableSize);
                    transforms.Add(new Vp8LTransform(type, codedWidth, bits, Vp8LInverseTransforms.BuildPalette(table)));
                    codedWidth = DivideRoundUp(codedWidth, bits);
                    if (features is not null)
                    {
                        features.ColorTableSize = tableSize;
                    }

                    break;
                }
            }
        }

        var pixels = DecodeEntropyCodedImage(ref reader, codedWidth, height, true, ref tableBudget, cancellationToken, features);

        // 逆变换按读到的相反顺序施加（RFC 9649 第 3.5 节）
        for (var i = transforms.Count - 1; i >= 0; i--)
        {
            pixels = Vp8LInverseTransforms.Apply(transforms[i], pixels, height, cancellationToken);
        }

        return pixels;
    }

    /// <summary>向上取整的 <c>value / 2^bits</c>（RFC 9649 第 3.5.1 节 DIV_ROUND_UP）。</summary>
    public static int DivideRoundUp(int value, int bits) => (int)(((long)value + (1L << bits) - 1) >> bits);

    /// <summary>
    /// 解码一幅熵编码的图像（RFC 9649 第 3.8.3 节）：颜色缓存信息、（仅主图）元前缀码、前缀码组、像素数据。
    /// </summary>
    private static uint[] DecodeEntropyCodedImage(ref Vp8LBitReader reader, int width, int height, bool isMain, ref long tableBudget, CancellationToken cancellationToken, Vp8LFeatures? features)
    {
        var cacheBits = 0;
        if (reader.ReadBits(1) == 1)
        {
            cacheBits = (int)reader.ReadBits(4);
            if (cacheBits < 1 || cacheBits > MaxColorCacheBits)
            {
                throw new InvalidImageContentException($"The WebP lossless bitstream declares a color cache of {cacheBits} bits (allowed: 1-{MaxColorCacheBits}).");
            }
        }

        // 元前缀码：只有主图可以带熵图像；熵图像本身以 isMain = false 解码，所以递归恰好一层
        int[]? metaCodes = null;
        var metaBits = 0;
        var metaWidth = 0;
        var groupCount = 1;
        if (isMain && reader.ReadBits(1) == 1)
        {
            metaBits = (int)reader.ReadBits(3) + TransformBlockBitsBase;
            metaWidth = DivideRoundUp(width, metaBits);
            var entropyImage = DecodeEntropyCodedImage(ref reader, metaWidth, DivideRoundUp(height, metaBits), false, ref tableBudget, cancellationToken, null);
            metaCodes = new int[entropyImage.Length];
            for (var i = 0; i < entropyImage.Length; i++)
            {
                metaCodes[i] = (int)((entropyImage[i] >> 8) & 0xFFFF);
                groupCount = Math.Max(groupCount, metaCodes[i] + 1);
            }
        }

        var groups = ReadPrefixCodeGroups(ref reader, groupCount, metaCodes, cacheBits, ref tableBudget);

        var pixels = new uint[(long)width * height];
        var image = new EntropyCodedImage(pixels, width, groups, metaCodes, metaBits, metaWidth, cacheBits);
        DecodePixels(ref reader, image, cancellationToken, features);

        if (features is not null && isMain)
        {
            features.ColorCacheBits = cacheBits;
            features.PrefixCodeGroups = groupCount;
        }

        return pixels;
    }

    /// <summary>
    /// 读全部前缀码组。熵图像没有引用到的组只读码长并校验，不建表。
    /// </summary>
    private static Vp8LPrefixCodeGroup?[] ReadPrefixCodeGroups(ref Vp8LBitReader reader, int groupCount, int[]? metaCodes, int cacheBits, ref long tableBudget)
    {
        if (groupCount > MaxPrefixCodeGroups)
        {
            throw new InvalidImageContentException("The WebP lossless bitstream declares too many prefix code groups.");
        }

        bool[]? used = null;
        if (metaCodes is not null)
        {
            used = new bool[groupCount];
            foreach (var code in metaCodes)
            {
                used[code] = true;
            }
        }

        var greenAlphabet = GreenCacheBase + (cacheBits > 0 ? 1 << cacheBits : 0);
        var lengths = new byte[greenAlphabet];
        var groups = new Vp8LPrefixCodeGroup?[groupCount];

        // 每组至少 5 位，所以这个循环在输入耗尽之前就会因截断而停下
        for (var g = 0; g < groupCount; g++)
        {
            if (used is not null && !used[g])
            {
                SkipPrefixCode(ref reader, lengths.AsSpan(0, greenAlphabet));
                SkipPrefixCode(ref reader, lengths.AsSpan(0, LiteralAlphabetSize));
                SkipPrefixCode(ref reader, lengths.AsSpan(0, LiteralAlphabetSize));
                SkipPrefixCode(ref reader, lengths.AsSpan(0, LiteralAlphabetSize));
                SkipPrefixCode(ref reader, lengths.AsSpan(0, DistanceAlphabetSize));
                continue;
            }

            var group = new Vp8LPrefixCodeGroup(
                ReadPrefixCode(ref reader, lengths.AsSpan(0, greenAlphabet)),
                ReadPrefixCode(ref reader, lengths.AsSpan(0, LiteralAlphabetSize)),
                ReadPrefixCode(ref reader, lengths.AsSpan(0, LiteralAlphabetSize)),
                ReadPrefixCode(ref reader, lengths.AsSpan(0, LiteralAlphabetSize)),
                ReadPrefixCode(ref reader, lengths.AsSpan(0, DistanceAlphabetSize)));

            tableBudget -= group.TableSize;
            if (tableBudget < 0)
            {
                throw new InvalidImageContentException("The WebP lossless bitstream's prefix codes need more table memory than its image size justifies.");
            }

            groups[g] = group;
        }

        return groups;
    }

    private static Vp8LPrefixCode ReadPrefixCode(ref Vp8LBitReader reader, Span<byte> lengths)
    {
        Vp8LPrefixCodeReader.ReadCodeLengths(ref reader, lengths);
        return Vp8LPrefixCode.Build(lengths);
    }

    private static void SkipPrefixCode(ref Vp8LBitReader reader, Span<byte> lengths)
    {
        Vp8LPrefixCodeReader.ReadCodeLengths(ref reader, lengths);
        Vp8LPrefixCode.Validate(lengths);
    }

    /// <summary>
    /// 解像素数据（RFC 9649 第 3.7.2.3 节）：字面量、LZ77 回溯、颜色缓存三种符号。
    /// </summary>
    /// <remarks>
    /// 每次循环至少产出一个像素，所以循环次数不超过像素数；单符号的码不消耗位，这个上界并不依赖输入长度。
    /// </remarks>
    private static void DecodePixels(ref Vp8LBitReader reader, EntropyCodedImage image, CancellationToken cancellationToken, Vp8LFeatures? features)
    {
        var pixels = image.Pixels;
        var width = image.Width;
        var total = pixels.Length;
        var cache = image.CacheBits > 0 ? new uint[1 << image.CacheBits] : null;
        var cacheShift = 32 - image.CacheBits;
        var group = image.Groups[0];
        long backwardReferences = 0;
        long cacheHits = 0;

        var position = 0;
        var x = 0;
        var y = 0;
        var checkedRow = -1;
        while (position < total)
        {
            if (y != checkedRow)
            {
                cancellationToken.ThrowIfCancellationRequested();
                checkedRow = y;
            }

            if (image.MetaCodes is not null)
            {
                group = image.Groups[image.MetaCodes[((y >> image.MetaBits) * image.MetaWidth) + (x >> image.MetaBits)]];
            }

            var symbol = group!.Green.ReadSymbol(ref reader);
            uint argb;
            if (symbol < LiteralAlphabetSize)
            {
                var red = (uint)group.Red.ReadSymbol(ref reader);
                var blue = (uint)group.Blue.ReadSymbol(ref reader);
                var alpha = (uint)group.Alpha.ReadSymbol(ref reader);
                argb = (alpha << 24) | (red << 16) | ((uint)symbol << 8) | blue;
            }
            else if (symbol < GreenCacheBase)
            {
                var length = ReadPrefixedValue(ref reader, symbol - LiteralAlphabetSize);
                var distanceCode = ReadPrefixedValue(ref reader, group.Distance.ReadSymbol(ref reader));
                var distance = Vp8LDistanceMap.ToDistance(distanceCode, width);

                // ★ 距离指到第一个像素之前 = 读一块还没解出来的内存（别的实现里就是越界读）
                if (distance > position)
                {
                    throw new InvalidImageContentException("A WebP lossless backward reference points before the first pixel.");
                }

                // ★ 长度越过图像末尾同样是损坏：截断它会让本包接受 libwebp 拒绝的文件，同一份上传在两边得出不同的结论
                if (length > total - position)
                {
                    throw new InvalidImageContentException("A WebP lossless backward reference runs past the end of the image.");
                }

                for (var i = 0; i < length; i++)
                {
                    var copied = pixels[position - distance];
                    pixels[position] = copied;
                    if (cache is not null)
                    {
                        cache[Vp8LPixel.CacheIndex(copied, cacheShift)] = copied;
                    }

                    position++;
                }

                backwardReferences++;
                y = position / width;
                x = position - (y * width);
                continue;
            }
            else
            {
                var index = symbol - GreenCacheBase;
                if (cache is null || index >= cache.Length)
                {
                    throw new InvalidImageContentException("A WebP lossless color cache index is out of range.");
                }

                argb = cache[index];
                cacheHits++;
            }

            pixels[position++] = argb;
            if (cache is not null)
            {
                cache[Vp8LPixel.CacheIndex(argb, cacheShift)] = argb;
            }

            if (++x == width)
            {
                x = 0;
                y++;
            }
        }

        if (features is not null)
        {
            features.BackwardReferences += backwardReferences;
            features.ColorCacheHits += cacheHits;
        }
    }

    /// <summary>
    /// 由长度 / 距离前缀码与额外位得到数值（RFC 9649 第 3.6.2.2 节）。
    /// </summary>
    private static int ReadPrefixedValue(ref Vp8LBitReader reader, int prefix)
    {
        if (prefix < 4)
        {
            return prefix + 1;
        }

        var extraBits = (prefix - 2) >> 1;
        var offset = (2 + (prefix & 1)) << extraBits;
        return offset + (int)reader.ReadBits(extraBits) + 1;
    }

    /// <summary>一幅熵编码图像的解码参数（避免把一长串参数在方法间传来传去）。</summary>
    private sealed record EntropyCodedImage(
        uint[] Pixels,
        int Width,
        Vp8LPrefixCodeGroup?[] Groups,
        int[]? MetaCodes,
        int MetaBits,
        int MetaWidth,
        int CacheBits);
}
