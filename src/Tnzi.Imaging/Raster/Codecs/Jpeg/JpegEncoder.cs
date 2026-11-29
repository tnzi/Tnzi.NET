namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// JPEG 编码器：基线顺序 DCT、三分量 YCbCr、JFIF APP0，附录 K 的量化表与 Huffman 表。
/// </summary>
/// <remarks>
/// <para>
/// 质量 1-100 按 IJG 的公式缩放附录 K 的量化表（质量 50 即原表，越高越细，100 时全为 1）。
/// 质量低于 90 时色度按 4:2:0 降采样（2×2 取平均），90 及以上保持 4:4:4：高质量的输出通常是为了保留细节，
/// 色度减半在彩色文字与细线边缘上是肉眼可见的。
/// </para>
/// <para>
/// ★ JPEG 没有 alpha 通道，带透明度的图先合成到白底上再编码。不合成的话，透明像素会按它的 RGB 原值编码：
/// 而透明像素的 RGB 通常是 0（<see cref="Rgba32.Transparent"/> 就是透明的黑），于是透明背景变成黑底，
/// 抗锯齿的半透明边缘变成一圈黑边。白底是文档、截图与网页最常见的背景。
/// </para>
/// <para>
/// 宽高不是 MCU 整数倍时，右侧与底部的不完整 MCU 用边缘像素复制补齐：补零（黑）会让边缘一行的色块被拉暗，
/// 解码器只取有效区域，补出来的部分不出现在结果里，但它们参与同一个块的 DCT。
/// </para>
/// </remarks>
internal static class JpegEncoder
{
    /// <summary>质量的下限。</summary>
    public const int MinQuality = 1;

    /// <summary>质量的上限。</summary>
    public const int MaxQuality = 100;

    /// <summary>质量低于这个值时色度按 4:2:0 降采样。</summary>
    public const int ChromaSubsamplingBelowQuality = 90;

    /// <summary>帧头的宽高字段是 16 位（B.2.2）。</summary>
    private const int MaxDimension = ushort.MaxValue;

    /// <summary>IJG 质量公式在质量 50 处分段：低于 50 时缩放系数为 5000 / q，否则为 200 - 2q（百分比）。</summary>
    private const int QualityPivot = 50;

    /// <summary>基线量化表的元素是 8 位（B.2.4.1，Pq = 0）。</summary>
    private const int MaxBaselineQuantizer = 255;

    /// <summary>电平偏移（A.3.1）。</summary>
    private const int LevelShift = 128;

    /// <summary>基线 8 位精度下 AC 系数的幅值上限（10 位，表 K.5 的最大位数）。</summary>
    private const int MaxAcMagnitude = 1023;

    /// <summary>基线 8 位精度下 DC 差值的幅值上限（11 位，表 K.3 的最大位数）。</summary>
    private const int MaxDcDifference = 2047;

    /// <summary>AC 游程编码里的「16 个 0」（ZRL）与块结束（EOB）符号。</summary>
    private const int ZeroRunSymbol = 0xF0;

    private const int EndOfBlockSymbol = 0x00;

    /// <summary>RGB → YCbCr 的定点小数位数（JFIF 1.02 公式 × 2^16）。</summary>
    private const int ColorScaleBits = 16;

    // JFIF 1.02 的 RGB → YCbCr 系数 × 2^16；每一行之和为 0 或 2^16，保证灰色精确映射到 Cb = Cr = 128
    private const int YFromR = 19595;   // 0.29900
    private const int YFromG = 38470;   // 0.58700
    private const int YFromB = 7471;    // 0.11400
    private const int CbFromR = 11059;  // 0.16874（取负）
    private const int CbFromG = 21709;  // 0.33126（取负）
    private const int CbFromB = 32768;  // 0.50000
    private const int CrFromR = 32768;  // 0.50000
    private const int CrFromG = 27439;  // 0.41869（取负）
    private const int CrFromB = 5329;   // 0.08131（取负）

    private static ReadOnlySpan<byte> JfifIdentifier => "JFIF\0"u8;

    private static readonly JpegHuffmanEncodingTable LuminanceDc = new(JpegStandardTables.LuminanceDcCounts, JpegStandardTables.LuminanceDcSymbols);
    private static readonly JpegHuffmanEncodingTable LuminanceAc = new(JpegStandardTables.LuminanceAcCounts, JpegStandardTables.LuminanceAcSymbols);
    private static readonly JpegHuffmanEncodingTable ChrominanceDc = new(JpegStandardTables.ChrominanceDcCounts, JpegStandardTables.ChrominanceDcSymbols);
    private static readonly JpegHuffmanEncodingTable ChrominanceAc = new(JpegStandardTables.ChrominanceAcCounts, JpegStandardTables.ChrominanceAcSymbols);

    /// <summary>
    /// 把一张图编码成 JPEG。
    /// </summary>
    /// <param name="image">要编码的图；带透明度时先合成到白底上。</param>
    /// <param name="quality">质量，1-100。</param>
    /// <returns>JPEG 文件的字节。</returns>
    public static byte[] Encode(RasterImage image, int quality)
    {
        Check.NotNull(image);
        Check.InRange(quality, MinQuality, MaxQuality);

        if (image.Width > MaxDimension || image.Height > MaxDimension)
        {
            throw new ArgumentException($"JPEG cannot store a {image.Width}x{image.Height} image; each side must be at most {MaxDimension} pixels.", nameof(image));
        }

        var subsample = quality < ChromaSubsamplingBelowQuality;
        var luminance = ScaleQuantization(JpegStandardTables.LuminanceQuantization, quality);
        var chrominance = ScaleQuantization(JpegStandardTables.ChrominanceQuantization, quality);

        var writer = new JpegBitWriter(EstimateCapacity(image));
        WriteHeaders(writer, image.Width, image.Height, subsample, luminance, chrominance);
        WriteScan(writer, image, subsample, luminance, chrominance);
        writer.FlushBits();
        writer.WriteMarker(JpegMarker.Eoi);
        return writer.ToArray();
    }

    /// <summary>
    /// 按 IJG 的质量公式缩放一张附录 K 的量化表：百分比 = q &lt; 50 ? 5000 / q : 200 - 2q，结果四舍五入并夹到 1-255。
    /// </summary>
    private static byte[] ScaleQuantization(ReadOnlySpan<byte> baseTable, int quality)
    {
        var percent = quality < QualityPivot ? 5000 / quality : 200 - (quality * 2);
        var table = new byte[JpegZigZag.BlockSize];
        for (var i = 0; i < table.Length; i++)
        {
            var value = ((baseTable[i] * percent) + 50) / 100;
            table[i] = (byte)Math.Clamp(value, 1, MaxBaselineQuantizer);
        }

        return table;
    }

    private static int EstimateCapacity(RasterImage image) => (int)Math.Min(((long)image.Width * image.Height / 2) + 4096, 1 << 26);

    /// <summary>SOI、JFIF APP0、DQT、SOF0、DHT、SOS。</summary>
    private static void WriteHeaders(JpegBitWriter writer, int width, int height, bool subsample, byte[] luminance, byte[] chrominance)
    {
        writer.WriteMarker(JpegMarker.Soi);

        // JFIF APP0：版本 1.01，无单位、像素宽高比 1:1，无缩略图
        writer.WriteMarker(JpegMarker.App0);
        writer.WriteUInt16(16);
        writer.WriteBytes(JfifIdentifier);
        writer.WriteBytes([1, 1, 0, 0, 1, 0, 1, 0, 0]);

        // DQT：两张 8 位表，按之字形顺序
        writer.WriteMarker(JpegMarker.Dqt);
        writer.WriteUInt16(2 + (2 * (1 + JpegZigZag.BlockSize)));
        WriteQuantizationTable(writer, 0, luminance);
        WriteQuantizationTable(writer, 1, chrominance);

        // SOF0：8 位、三个分量；Y 在 4:2:0 时是 2×2
        writer.WriteMarker(JpegMarker.Sof0);
        writer.WriteUInt16(8 + (3 * 3));
        writer.WriteByte(JpegFrame.SupportedPrecision);
        writer.WriteUInt16(height);
        writer.WriteUInt16(width);
        writer.WriteByte(3);
        writer.WriteBytes([1, (byte)(subsample ? 0x22 : 0x11), 0]);
        writer.WriteBytes([2, 0x11, 1]);
        writer.WriteBytes([3, 0x11, 1]);

        // DHT：四张表放在一个段里
        writer.WriteMarker(JpegMarker.Dht);
        writer.WriteUInt16(2 + TableLength(LuminanceDc) + TableLength(LuminanceAc) + TableLength(ChrominanceDc) + TableLength(ChrominanceAc));
        WriteHuffmanTable(writer, 0x00, LuminanceDc);
        WriteHuffmanTable(writer, 0x10, LuminanceAc);
        WriteHuffmanTable(writer, 0x01, ChrominanceDc);
        WriteHuffmanTable(writer, 0x11, ChrominanceAc);

        // SOS：三个分量交织，Y 用表 0，Cb / Cr 用表 1；顺序模式的 Ss=0、Se=63、Ah=Al=0
        writer.WriteMarker(JpegMarker.Sos);
        writer.WriteUInt16(6 + (2 * 3));
        writer.WriteByte(3);
        writer.WriteBytes([1, 0x00, 2, 0x11, 3, 0x11]);
        writer.WriteBytes([0, JpegZigZag.LastIndex, 0]);
    }

    private static void WriteQuantizationTable(JpegBitWriter writer, int id, byte[] table)
    {
        writer.WriteByte((byte)id);
        foreach (var natural in JpegZigZag.ToNatural)
        {
            writer.WriteByte(table[natural]);
        }
    }

    private static int TableLength(JpegHuffmanEncodingTable table) => 1 + JpegHuffmanTable.MaxCodeLength + table.Symbols.Length;

    private static void WriteHuffmanTable(JpegBitWriter writer, byte classAndId, JpegHuffmanEncodingTable table)
    {
        writer.WriteByte(classAndId);
        writer.WriteBytes(table.Counts);
        writer.WriteBytes(table.Symbols);
    }

    /// <summary>
    /// 熵编码数据：逐个 MCU 行把像素换成 YCbCr 条带（补齐到 MCU），再逐块变换、量化、编码。
    /// </summary>
    private static void WriteScan(JpegBitWriter writer, RasterImage image, bool subsample, byte[] luminance, byte[] chrominance)
    {
        var mcuSize = subsample ? 2 * JpegComponent.BlockEdge : JpegComponent.BlockEdge;
        var mcusPerLine = (image.Width + mcuSize - 1) / mcuSize;
        var mcuRows = (image.Height + mcuSize - 1) / mcuSize;
        var stride = mcusPerLine * mcuSize;

        var luma = new byte[stride * mcuSize];
        var blue = new byte[stride * mcuSize];
        var red = new byte[stride * mcuSize];

        var lumaDivisors = Divisors(luminance);
        var chromaDivisors = Divisors(chrominance);
        Span<int> block = stackalloc int[JpegZigZag.BlockSize];
        Span<int> predictors = stackalloc int[3];

        for (var mcuY = 0; mcuY < mcuRows; mcuY++)
        {
            FillStrip(image, mcuY * mcuSize, mcuSize, stride, luma, blue, red);

            for (var mcuX = 0; mcuX < mcusPerLine; mcuX++)
            {
                var x = mcuX * mcuSize;

                // 4:2:0 的 MCU 是 4 个亮度块（左上、右上、左下、右下）加各一个 2×2 平均后的色度块；4:4:4 各一个块
                var lumaBlocks = subsample ? 4 : 1;
                for (var i = 0; i < lumaBlocks; i++)
                {
                    LoadBlock(luma, stride, x + ((i & 1) * JpegComponent.BlockEdge), (i >> 1) * JpegComponent.BlockEdge, block);
                    EncodeBlock(writer, block, lumaDivisors, ref predictors[0], LuminanceDc, LuminanceAc);
                }

                LoadChromaBlock(blue, stride, x, subsample, block);
                EncodeBlock(writer, block, chromaDivisors, ref predictors[1], ChrominanceDc, ChrominanceAc);
                LoadChromaBlock(red, stride, x, subsample, block);
                EncodeBlock(writer, block, chromaDivisors, ref predictors[2], ChrominanceDc, ChrominanceAc);
            }
        }
    }

    /// <summary>量化除数：量化值 × 正向 DCT 输出的放大倍数。</summary>
    private static int[] Divisors(byte[] table)
    {
        var divisors = new int[table.Length];
        for (var i = 0; i < table.Length; i++)
        {
            divisors[i] = table[i] * JpegForwardDct.OutputScale;
        }

        return divisors;
    }

    /// <summary>
    /// 把图片从 <paramref name="top"/> 开始的 <paramref name="rows"/> 行换成 Y、Cb、Cr 三个条带，
    /// 超出图片的行与列复制最后一行、最后一列。
    /// </summary>
    private static void FillStrip(RasterImage image, int top, int rows, int stride, byte[] luma, byte[] blue, byte[] red)
    {
        var width = image.Width;
        for (var row = 0; row < rows; row++)
        {
            var target = row * stride;
            var sourceRow = Math.Min(top + row, image.Height - 1);
            if (top + row >= image.Height)
            {
                // 底部补齐：复制上一行（已经换算过的条带行）
                var previous = (row - 1) * stride;
                luma.AsSpan(previous, stride).CopyTo(luma.AsSpan(target, stride));
                blue.AsSpan(previous, stride).CopyTo(blue.AsSpan(target, stride));
                red.AsSpan(previous, stride).CopyTo(red.AsSpan(target, stride));
                continue;
            }

            var pixels = image.GetRowSpan(sourceRow);
            for (var x = 0; x < width; x++)
            {
                var (y, cb, cr) = ToYCbCr(pixels[x]);
                luma[target + x] = y;
                blue[target + x] = cb;
                red[target + x] = cr;
            }

            luma.AsSpan(target + width, stride - width).Fill(luma[target + width - 1]);
            blue.AsSpan(target + width, stride - width).Fill(blue[target + width - 1]);
            red.AsSpan(target + width, stride - width).Fill(red[target + width - 1]);
        }
    }

    /// <summary>
    /// 先把 alpha 合成到白底上，再按 JFIF 1.02 换成全范围 YCbCr。
    /// </summary>
    private static (byte Y, byte Cb, byte Cr) ToYCbCr(Rgba32 pixel)
    {
        int r = pixel.R, g = pixel.G, b = pixel.B;
        if (pixel.A != 255)
        {
            var alpha = pixel.A;
            var white = 255 * (255 - alpha);
            r = ((r * alpha) + white + 127) / 255;
            g = ((g * alpha) + white + 127) / 255;
            b = ((b * alpha) + white + 127) / 255;
        }

        const int half = 1 << (ColorScaleBits - 1);
        const int chromaOffset = (LevelShift << ColorScaleBits) + half - 1;
        var y = ((YFromR * r) + (YFromG * g) + (YFromB * b) + half) >> ColorScaleBits;
        var cb = ((-CbFromR * r) - (CbFromG * g) + (CbFromB * b) + chromaOffset) >> ColorScaleBits;
        var cr = ((CrFromR * r) - (CrFromG * g) - (CrFromB * b) + chromaOffset) >> ColorScaleBits;
        return ((byte)y, (byte)cb, (byte)cr);
    }

    /// <summary>从条带里取一个 8×8 块，减去电平偏移。</summary>
    private static void LoadBlock(byte[] strip, int stride, int left, int top, Span<int> block)
    {
        for (var row = 0; row < JpegComponent.BlockEdge; row++)
        {
            var source = strip.AsSpan(((top + row) * stride) + left, JpegComponent.BlockEdge);
            for (var column = 0; column < JpegComponent.BlockEdge; column++)
            {
                block[(row * JpegComponent.BlockEdge) + column] = source[column] - LevelShift;
            }
        }
    }

    /// <summary>取一个色度块：4:2:0 时是 16×16 区域 2×2 平均后的 8×8，4:4:4 时直接取 8×8。</summary>
    private static void LoadChromaBlock(byte[] strip, int stride, int left, bool subsample, Span<int> block)
    {
        if (!subsample)
        {
            LoadBlock(strip, stride, left, 0, block);
            return;
        }

        for (var row = 0; row < JpegComponent.BlockEdge; row++)
        {
            var upper = strip.AsSpan((2 * row * stride) + left, 2 * JpegComponent.BlockEdge);
            var lower = strip.AsSpan((((2 * row) + 1) * stride) + left, 2 * JpegComponent.BlockEdge);
            for (var column = 0; column < JpegComponent.BlockEdge; column++)
            {
                var sum = upper[2 * column] + upper[(2 * column) + 1] + lower[2 * column] + lower[(2 * column) + 1];
                block[(row * JpegComponent.BlockEdge) + column] = ((sum + 2) >> 2) - LevelShift;
            }
        }
    }

    /// <summary>
    /// 变换、量化（四舍五入，远离零）并按 F.1.2 编码一个块：DC 差值，然后 AC 游程。
    /// </summary>
    private static void EncodeBlock(JpegBitWriter writer, Span<int> block, int[] divisors, ref int predictor, JpegHuffmanEncodingTable dc, JpegHuffmanEncodingTable ac)
    {
        JpegForwardDct.Transform(block);

        var natural = JpegZigZag.ToNatural;
        var dcValue = Quantize(block[0], divisors[0]);
        var difference = Math.Clamp(dcValue - predictor, -MaxDcDifference, MaxDcDifference);
        predictor += difference;
        WriteValue(writer, dc, 0, difference);

        var run = 0;
        for (var k = 1; k < JpegZigZag.BlockSize; k++)
        {
            var index = natural[k];
            var value = Math.Clamp(Quantize(block[index], divisors[index]), -MaxAcMagnitude, MaxAcMagnitude);
            if (value == 0)
            {
                run++;
                continue;
            }

            while (run > 15)
            {
                ac.Write(writer, ZeroRunSymbol);
                run -= 16;
            }

            WriteValue(writer, ac, run, value);
            run = 0;
        }

        if (run > 0)
        {
            ac.Write(writer, EndOfBlockSymbol);
        }
    }

    private static int Quantize(int value, int divisor) =>
        value >= 0 ? (value + (divisor >> 1)) / divisor : -((-value + (divisor >> 1)) / divisor);

    /// <summary>
    /// 写一个（游程，值）：符号是游程 × 16 + 位数，之后是值的低位（负数写成 值 - 1 的补码低位，F.1.2.1）。
    /// </summary>
    private static void WriteValue(JpegBitWriter writer, JpegHuffmanEncodingTable table, int run, int value)
    {
        var magnitude = Math.Abs(value);
        var size = magnitude == 0 ? 0 : 32 - BitOperations.LeadingZeroCount((uint)magnitude);
        table.Write(writer, (run << 4) | size);
        writer.WriteBits(value < 0 ? value - 1 : value, size);
    }
}
