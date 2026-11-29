namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8L 无损码流编码器：减绿 + 预测变换（不超过 256 色时另试颜色索引，取小的），LZ77 回溯，可选颜色缓存，
/// 一组前缀码（不用熵图像）。
/// </summary>
/// <remarks>
/// <para>
/// 预测模式按块选：对每个块试遍 14 种模式，以残差的「近似位数」（每通道 log2(1 + |残差|) 之和）为代价取最小。
/// 这比按直方图熵挑模式粗糙，但只要一次遍历，压缩率已经接近 libwebp 的低档位。
/// </para>
/// <para>
/// 颜色缓存位数在几个候选里按估算的熵（直方图的香农熵 + 额外位）挑；不划算时不用缓存。
/// </para>
/// </remarks>
internal static class Vp8LEncoder
{
    /// <summary>预测变换的块大小位数：大图 16×16，小图 8×8（小图上块数少，模式图的开销不明显）。</summary>
    private const int LargeImagePredictorBits = 4;
    private const int SmallImagePredictorBits = 3;
    private const int SmallImagePixels = 256 * 256;

    /// <summary>主图码长的上限（RFC 9649：码长 1..15）。</summary>
    private const int MaxCodeLength = Vp8LPrefixCode.MaxCodeLength;

    /// <summary>每通道残差的近似位数表（下标为残差字节，按有符号值取绝对值）。</summary>
    private static readonly int[] ResidualCostTable = BuildResidualCostTable();

    /// <summary>尝试的颜色缓存位数（0 = 不用）。</summary>
    private static ReadOnlySpan<byte> CacheBitsCandidates => [0, 4, 6, 8, 10];

    /// <summary>
    /// 编出一个完整的 <c>VP8L</c> 块内容（5 字节头 + 码流）。
    /// </summary>
    /// <param name="image">图像，宽高都不超过 <see cref="Vp8LDecoder.MaxDimension"/>。</param>
    public static byte[] Encode(RasterImage image)
    {
        var source = image.GetPixelSpan();
        var argb = new uint[source.Length];
        for (var i = 0; i < argb.Length; i++)
        {
            argb[i] = Vp8LPixel.FromRgba(source[i]);
        }

        var alphaIsUsed = !image.IsOpaque();
        var predicted = EncodePredicted(argb, image.Width, image.Height, alphaIsUsed);

        // 不超过 256 种颜色时再试一次调色板，取小的那个（图标、截图、二维码与验证码图通常是这种）
        var palette = TryBuildPalette(argb);
        if (palette is null)
        {
            return predicted;
        }

        var indexed = EncodeIndexed(argb, palette, image.Width, image.Height, alphaIsUsed);
        return indexed.Length < predicted.Length ? indexed : predicted;
    }

    /// <summary>VP8L 头：签名、14 位宽减一、14 位高减一、alpha_is_used、3 位版本号 0（RFC 9649 第 3.4 节）。</summary>
    private static Vp8LBitWriter StartBitstream(int width, int height, bool alphaIsUsed, int capacity)
    {
        var writer = new Vp8LBitWriter(capacity);
        writer.WriteBits(Vp8LDecoder.Signature, 8);
        writer.WriteBits((uint)(width - 1), 14);
        writer.WriteBits((uint)(height - 1), 14);
        writer.WriteBits(alphaIsUsed ? 1u : 0u, 1);
        writer.WriteBits(0, 3);
        return writer;
    }

    /// <summary>减绿 + 预测变换。</summary>
    private static byte[] EncodePredicted(uint[] source, int width, int height, bool alphaIsUsed)
    {
        var writer = StartBitstream(width, height, alphaIsUsed, (source.Length * 2) + 64);

        // 减绿：解码端最后做（变换按读到的相反顺序逆施加），所以最先写
        var argb = (uint[])source.Clone();
        SubtractGreen(argb);
        writer.WriteBits(1, 1);
        writer.WriteBits((uint)Vp8LTransformType.SubtractGreen, 2);

        var bits = argb.Length <= SmallImagePixels ? SmallImagePredictorBits : LargeImagePredictorBits;
        var (modes, residuals) = ApplyPredictor(argb, width, height, bits);
        writer.WriteBits(1, 1);
        writer.WriteBits((uint)Vp8LTransformType.Predictor, 2);
        writer.WriteBits((uint)(bits - 2), 3);
        WriteEntropyCodedImage(writer, modes, Vp8LDecoder.DivideRoundUp(width, bits), false);

        writer.WriteBits(0, 1);
        WriteEntropyCodedImage(writer, residuals, width, true);
        return writer.ToArray();
    }

    /// <summary>
    /// 收集全部颜色；超过 256 种返回 null。调色板按 ARGB 数值排序，相邻项的差（码流里存的是差分）更小。
    /// </summary>
    private static uint[]? TryBuildPalette(uint[] argb)
    {
        var colors = new HashSet<uint>();
        foreach (var pixel in argb)
        {
            if (colors.Add(pixel) && colors.Count > Vp8LInverseTransforms.PaletteSize)
            {
                return null;
            }
        }

        var palette = colors.ToArray();
        Array.Sort(palette);
        return palette;
    }

    /// <summary>
    /// 颜色索引变换（RFC 9649 第 3.5.4 节）：像素换成调色板下标放进绿色通道，不超过 16 色时几个下标打包进一个像素。
    /// </summary>
    private static byte[] EncodeIndexed(uint[] argb, uint[] palette, int width, int height, bool alphaIsUsed)
    {
        var writer = StartBitstream(width, height, alphaIsUsed, argb.Length + 1024);

        var indexOf = new Dictionary<uint, int>(palette.Length);
        var deltas = new uint[palette.Length];
        for (var i = 0; i < palette.Length; i++)
        {
            indexOf[palette[i]] = i;
            deltas[i] = i == 0 ? palette[0] : Vp8LPixel.Subtract(palette[i], palette[i - 1]);
        }

        writer.WriteBits(1, 1);
        writer.WriteBits((uint)Vp8LTransformType.ColorIndexing, 2);
        writer.WriteBits((uint)(palette.Length - 1), 8);
        WriteEntropyCodedImage(writer, deltas, palette.Length, false);
        writer.WriteBits(0, 1);

        var bits = Vp8LInverseTransforms.PackingBits(palette.Length);
        var packedWidth = Vp8LDecoder.DivideRoundUp(width, bits);
        var bitsPerIndex = 8 >> bits;
        var packed = new uint[packedWidth * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = (uint)indexOf[argb[(y * width) + x]];
                packed[(y * packedWidth) + (x >> bits)] |= index << (8 + ((x & ((1 << bits) - 1)) * bitsPerIndex));
            }
        }

        for (var i = 0; i < packed.Length; i++)
        {
            packed[i] |= Vp8LPixel.OpaqueBlack;
        }

        WriteEntropyCodedImage(writer, packed, packedWidth, true);
        return writer.ToArray();
    }

    private static void SubtractGreen(uint[] argb)
    {
        for (var i = 0; i < argb.Length; i++)
        {
            var pixel = argb[i];
            var green = (pixel >> 8) & 0xFF;
            var red = (((pixel >> 16) & 0xFF) - green) & 0xFF;
            var blue = ((pixel & 0xFF) - green) & 0xFF;
            argb[i] = (pixel & 0xFF00FF00u) | (red << 16) | blue;
        }
    }

    /// <summary>
    /// 为每个块选预测模式，并算出全图残差。
    /// </summary>
    /// <returns>模式子图（模式在绿色通道）与残差图。</returns>
    private static (uint[] Modes, uint[] Residuals) ApplyPredictor(uint[] argb, int width, int height, int bits)
    {
        var blocksWide = Vp8LDecoder.DivideRoundUp(width, bits);
        var blocksHigh = Vp8LDecoder.DivideRoundUp(height, bits);
        var modes = new uint[blocksWide * blocksHigh];
        var blockSize = 1 << bits;

        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                var x0 = bx * blockSize;
                var y0 = by * blockSize;
                var x1 = Math.Min(width, x0 + blockSize);
                var y1 = Math.Min(height, y0 + blockSize);
                var mode = ChooseMode(argb, width, x0, y0, x1, y1);
                modes[(by * blocksWide) + bx] = Vp8LPixel.OpaqueBlack | ((uint)mode << 8);
            }
        }

        var residuals = new uint[argb.Length];
        for (var y = 0; y < height; y++)
        {
            var modesRow = (y >> bits) * blocksWide;
            for (var x = 0; x < width; x++)
            {
                var index = (y * width) + x;
                var mode = (int)((modes[modesRow + (x >> bits)] >> 8) & 0xF);
                residuals[index] = Vp8LPixel.Subtract(argb[index], Vp8LPredictor.Predict(mode, argb, index, x, width));
            }
        }

        return (modes, residuals);
    }

    private static int ChooseMode(uint[] argb, int width, int x0, int y0, int x1, int y1)
    {
        // 首行与首列的预测与模式无关，不计入代价
        var startX = Math.Max(1, x0);
        var startY = Math.Max(1, y0);
        if (startX >= x1 || startY >= y1)
        {
            return 0;
        }

        var bestMode = 0;
        var bestCost = long.MaxValue;
        for (var mode = 0; mode < Vp8LPredictor.ModeCount; mode++)
        {
            long cost = 0;
            for (var y = startY; y < y1 && cost < bestCost; y++)
            {
                for (var x = startX; x < x1; x++)
                {
                    var index = (y * width) + x;
                    cost += ResidualCost(Vp8LPixel.Subtract(argb[index], Vp8LPredictor.Predict(mode, argb, index, x, width)));
                }
            }

            if (cost < bestCost)
            {
                bestCost = cost;
                bestMode = mode;
            }
        }

        return bestMode;
    }

    /// <summary>残差的近似位数：每个通道按有符号值的 log2(1 + |v|)，查表。</summary>
    private static int ResidualCost(uint residual) =>
        ResidualCostTable[(int)(residual >> 24)] + ResidualCostTable[(int)((residual >> 16) & 0xFF)]
        + ResidualCostTable[(int)((residual >> 8) & 0xFF)] + ResidualCostTable[(int)(residual & 0xFF)];

    /// <summary>
    /// 写一幅熵编码的图像：颜色缓存信息、（主图）元前缀码标志、五个前缀码、记号。
    /// </summary>
    private static void WriteEntropyCodedImage(Vp8LBitWriter writer, uint[] argb, int width, bool isMain)
    {
        var tokens = Vp8LBackwardReferences.Find(argb, width);
        var cacheBits = isMain ? ChooseCacheBits(argb, tokens) : 0;

        if (cacheBits > 0)
        {
            writer.WriteBits(1, 1);
            writer.WriteBits((uint)cacheBits, 4);
        }
        else
        {
            writer.WriteBits(0, 1);
        }

        if (isMain)
        {
            writer.WriteBits(0, 1);
        }

        var histograms = new Histograms(cacheBits);
        Walk(argb, tokens, cacheBits, histograms, null, null);

        var codes = new[]
        {
            Vp8LHuffmanCode.FromHistogram(histograms.Green, MaxCodeLength),
            Vp8LHuffmanCode.FromHistogram(histograms.Red, MaxCodeLength),
            Vp8LHuffmanCode.FromHistogram(histograms.Blue, MaxCodeLength),
            Vp8LHuffmanCode.FromHistogram(histograms.Alpha, MaxCodeLength),
            Vp8LHuffmanCode.FromHistogram(histograms.Distance, MaxCodeLength),
        };

        foreach (var code in codes)
        {
            Vp8LPrefixCodeWriter.Write(writer, code);
        }

        Walk(argb, tokens, cacheBits, null, writer, codes);
    }

    /// <summary>
    /// 按估算的熵在候选位数里挑颜色缓存（含不用缓存）。
    /// </summary>
    private static int ChooseCacheBits(uint[] argb, List<Vp8LToken> tokens)
    {
        var best = 0;
        var bestCost = double.MaxValue;
        foreach (var bits in CacheBitsCandidates)
        {
            var histograms = new Histograms(bits);
            Walk(argb, tokens, bits, histograms, null, null);
            var cost = histograms.EstimateBits();
            if (cost < bestCost)
            {
                bestCost = cost;
                best = bits;
            }
        }

        return best;
    }

    /// <summary>
    /// 按解码端的顺序走一遍记号（维护同样的颜色缓存）：要么累计直方图，要么写出符号。
    /// </summary>
    private static void Walk(uint[] argb, List<Vp8LToken> tokens, int cacheBits, Histograms? histograms, Vp8LBitWriter? writer, Vp8LHuffmanCode[]? codes)
    {
        var cache = cacheBits > 0 ? new uint[1 << cacheBits] : null;
        var cacheShift = 32 - cacheBits;
        var position = 0;

        foreach (var token in tokens)
        {
            if (token.IsCopy)
            {
                var (lengthPrefix, lengthExtraBits, lengthExtra) = EncodePrefixedValue(token.Length);
                var (distancePrefix, distanceExtraBits, distanceExtra) = EncodePrefixedValue(token.DistanceCode);
                if (histograms is not null)
                {
                    histograms.Green[Vp8LDecoder.LiteralAlphabetSize + lengthPrefix]++;
                    histograms.Distance[distancePrefix]++;
                    histograms.ExtraBits += lengthExtraBits + distanceExtraBits;
                }
                else
                {
                    codes![0].WriteSymbol(writer!, Vp8LDecoder.LiteralAlphabetSize + lengthPrefix);
                    writer!.WriteBits((uint)lengthExtra, lengthExtraBits);
                    codes[4].WriteSymbol(writer, distancePrefix);
                    writer.WriteBits((uint)distanceExtra, distanceExtraBits);
                }

                if (cache is not null)
                {
                    for (var i = 0; i < token.Length; i++)
                    {
                        var copied = argb[position + i];
                        cache[Vp8LPixel.CacheIndex(copied, cacheShift)] = copied;
                    }
                }

                position += token.Length;
                continue;
            }

            var pixel = argb[position++];
            if (cache is not null)
            {
                var index = Vp8LPixel.CacheIndex(pixel, cacheShift);
                if (cache[index] == pixel)
                {
                    var symbol = Vp8LDecoder.LiteralAlphabetSize + Vp8LDecoder.LengthPrefixCount + index;
                    if (histograms is not null)
                    {
                        histograms.Green[symbol]++;
                    }
                    else
                    {
                        codes![0].WriteSymbol(writer!, symbol);
                    }

                    continue;
                }

                cache[index] = pixel;
            }

            var alpha = (int)(pixel >> 24);
            var red = (int)((pixel >> 16) & 0xFF);
            var green = (int)((pixel >> 8) & 0xFF);
            var blue = (int)(pixel & 0xFF);
            if (histograms is not null)
            {
                histograms.Green[green]++;
                histograms.Red[red]++;
                histograms.Blue[blue]++;
                histograms.Alpha[alpha]++;
            }
            else
            {
                codes![0].WriteSymbol(writer!, green);
                codes[1].WriteSymbol(writer!, red);
                codes[2].WriteSymbol(writer!, blue);
                codes[3].WriteSymbol(writer!, alpha);
            }
        }
    }

    /// <summary>
    /// 数值 → 前缀码 + 额外位（RFC 9649 第 3.6.2.2 节的逆过程）。
    /// </summary>
    /// <param name="value">长度或距离码，至少 1。</param>
    internal static (int Prefix, int ExtraBits, int Extra) EncodePrefixedValue(int value)
    {
        if (value <= 4)
        {
            return (value - 1, 0, 0);
        }

        var delta = value - 1;
        var highBit = BitOperations.Log2((uint)delta);
        var second = (delta >> (highBit - 1)) & 1;
        var extraBits = highBit - 1;
        return ((2 * highBit) + second, extraBits, delta & ((1 << extraBits) - 1));
    }

    private static int[] BuildResidualCostTable()
    {
        var table = new int[256];
        for (var v = 0; v < 256; v++)
        {
            var magnitude = Math.Min(v, 256 - v);
            table[v] = (int)Math.Round(16 * Math.Log2(1 + magnitude));
        }

        return table;
    }

    /// <summary>一组前缀码对应的五个直方图。</summary>
    private sealed class Histograms(int cacheBits)
    {
        public long[] Green { get; } = new long[Vp8LDecoder.LiteralAlphabetSize + Vp8LDecoder.LengthPrefixCount + (cacheBits > 0 ? 1 << cacheBits : 0)];

        public long[] Red { get; } = new long[Vp8LDecoder.LiteralAlphabetSize];

        public long[] Blue { get; } = new long[Vp8LDecoder.LiteralAlphabetSize];

        public long[] Alpha { get; } = new long[Vp8LDecoder.LiteralAlphabetSize];

        public long[] Distance { get; } = new long[Vp8LDecoder.DistanceAlphabetSize];

        public long ExtraBits { get; set; }

        /// <summary>香农熵之和加额外位：编码后数据部分的位数估计。</summary>
        public double EstimateBits() => Entropy(Green) + Entropy(Red) + Entropy(Blue) + Entropy(Alpha) + Entropy(Distance) + ExtraBits;

        private static double Entropy(long[] histogram)
        {
            long total = 0;
            foreach (var count in histogram)
            {
                total += count;
            }

            double bits = 0;
            foreach (var count in histogram)
            {
                if (count > 0)
                {
                    bits += count * Math.Log2((double)total / count);
                }
            }

            return bits;
        }
    }
}
