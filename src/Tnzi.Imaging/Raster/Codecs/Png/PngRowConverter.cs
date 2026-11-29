namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 把一行还原滤波后的原始样本换算成 <see cref="Rgba32"/>：五种颜色类型、各自合法的位深、PLTE 与 tRNS。
/// </summary>
/// <remarks>
/// <para>
/// 每次解码建一个实例（持有这张图的调色板与透明色键），解码器本身因此保持无状态。
/// </para>
/// <para>
/// 低位深灰度按 v × 255 / (2^位深 - 1) 放大到 8 位（1 位 → 0/255，2 位 → ×85，4 位 → ×17），
/// 16 位样本按 v / 257 四舍五入到 8 位（第 13.12 节的线性缩放）。
/// tRNS 的透明色键在<b>原始位深</b>上比较（16 位图比 16 位值，第 11.3.2.1 节），然后才缩放。
/// </para>
/// </remarks>
internal sealed class PngRowConverter
{
    /// <summary>调色板最多 256 项（第 11.2.3 节）；表总是建满 256 项，索引不必再做越界判断。</summary>
    private const int PaletteCapacity = 256;

    /// <summary>tRNS 对灰度图是一个 16 位值（第 11.3.2.1 节）。</summary>
    private const int GrayKeyLength = 2;

    /// <summary>tRNS 对真彩色图是三个 16 位值。</summary>
    private const int RgbKeyLength = 6;

    /// <summary>没有透明色键。</summary>
    private const int NoKey = -1;

    private readonly PngColorType _colorType;
    private readonly int _bitDepth;
    private readonly Rgba32[] _palette;
    private readonly int _grayKey;
    private readonly int _redKey;
    private readonly int _greenKey;
    private readonly int _blueKey;

    private PngRowConverter(PngHeader header, Rgba32[] palette, int grayKey, int redKey, int greenKey, int blueKey)
    {
        _colorType = header.ColorType;
        _bitDepth = header.BitDepth;
        _palette = palette;
        _grayKey = grayKey;
        _redKey = redKey;
        _greenKey = greenKey;
        _blueKey = blueKey;
    }

    /// <summary>
    /// 按 IHDR、PLTE 与 tRNS 建一个换算器。
    /// </summary>
    /// <param name="header">图像头。</param>
    /// <param name="palette">PLTE 数据（调用方已校验长度是 3 的倍数且不超过 256 项）；非索引图忽略。</param>
    /// <param name="transparency">tRNS 数据；没有时为空。</param>
    /// <remarks>
    /// <para>
    /// 调色板总是建满 256 项，PLTE 之外的项重复调色板的<b>最后一项</b>（含它的 alpha）：越界索引是损坏文件，
    /// 这样显示与 Chromium 一致（Skia 的 <c>SkPngCodecBase::createColorTable</c> 用最后一种颜色补齐调色板），
    /// 解出的像素与用户在浏览器里看到的相同，也比为一个像素拒绝整张图更合适。
    /// </para>
    /// <para>
    /// 索引图的 tRNS 比调色板长时只取前面与调色板等长的部分（同一处 Skia 代码的做法）。
    /// 灰度与真彩色的 tRNS 长度不对或色键超出位深时整块忽略，与 libpng 对辅助块的处理一致；
    /// tRNS 不影响任何缓冲区的大小，截断或忽略它都不会带来越界。
    /// </para>
    /// </remarks>
    public static PngRowConverter Create(PngHeader header, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> transparency)
    {
        var table = new Rgba32[PaletteCapacity];
        table.AsSpan().Fill(Rgba32.Black);

        var grayKey = NoKey;
        var redKey = NoKey;
        var greenKey = NoKey;
        var blueKey = NoKey;
        var maxSample = (1 << header.BitDepth) - 1;

        switch (header.ColorType)
        {
            case PngColorType.Indexed:
                var entries = Math.Min(palette.Length / 3, PaletteCapacity);
                var alphas = transparency[..Math.Min(transparency.Length, entries)];
                for (var i = 0; i < entries; i++)
                {
                    var alpha = i < alphas.Length ? alphas[i] : (byte)255;
                    table[i] = new Rgba32(palette[i * 3], palette[(i * 3) + 1], palette[(i * 3) + 2], alpha);
                }

                if (entries > 0)
                {
                    table.AsSpan(entries).Fill(table[entries - 1]);
                }

                break;

            case PngColorType.Grayscale when transparency.Length == GrayKeyLength:
                var gray = BinaryPrimitives.ReadUInt16BigEndian(transparency);
                grayKey = gray <= maxSample ? gray : NoKey;
                break;

            case PngColorType.Truecolor when transparency.Length == RgbKeyLength:
                var red = BinaryPrimitives.ReadUInt16BigEndian(transparency);
                var green = BinaryPrimitives.ReadUInt16BigEndian(transparency[2..]);
                var blue = BinaryPrimitives.ReadUInt16BigEndian(transparency[4..]);
                if (red <= maxSample && green <= maxSample && blue <= maxSample)
                {
                    redKey = red;
                    greenKey = green;
                    blueKey = blue;
                }

                break;
        }

        return new PngRowConverter(header, table, grayKey, redKey, greenKey, blueKey);
    }

    /// <summary>
    /// 换算一行。
    /// </summary>
    /// <param name="raw">还原滤波后的一行字节，至少容纳 <paramref name="destination"/> 那么多像素。</param>
    /// <param name="destination">输出像素，长度就是这一行的像素数。</param>
    public void Convert(ReadOnlySpan<byte> raw, Span<Rgba32> destination)
    {
        switch (_colorType)
        {
            case PngColorType.Grayscale when _bitDepth < 8:
                ConvertPackedGray(raw, destination);
                break;
            case PngColorType.Grayscale when _bitDepth == 8:
                ConvertGray8(raw, destination);
                break;
            case PngColorType.Grayscale:
                ConvertGray16(raw, destination);
                break;
            case PngColorType.Indexed:
                ConvertIndexed(raw, destination);
                break;
            case PngColorType.Truecolor when _bitDepth == 8:
                ConvertRgb8(raw, destination);
                break;
            case PngColorType.Truecolor:
                ConvertRgb16(raw, destination);
                break;
            case PngColorType.GrayscaleAlpha when _bitDepth == 8:
                for (var x = 0; x < destination.Length; x++)
                {
                    var g = raw[x * 2];
                    destination[x] = new Rgba32(g, g, g, raw[(x * 2) + 1]);
                }

                break;
            case PngColorType.GrayscaleAlpha:
                for (var x = 0; x < destination.Length; x++)
                {
                    var g = To8Bit(raw, x * 4);
                    destination[x] = new Rgba32(g, g, g, To8Bit(raw, (x * 4) + 2));
                }

                break;
            case PngColorType.TruecolorAlpha when _bitDepth == 8:
                for (var x = 0; x < destination.Length; x++)
                {
                    var i = x * 4;
                    destination[x] = new Rgba32(raw[i], raw[i + 1], raw[i + 2], raw[i + 3]);
                }

                break;
            default:
                for (var x = 0; x < destination.Length; x++)
                {
                    var i = x * 8;
                    destination[x] = new Rgba32(To8Bit(raw, i), To8Bit(raw, i + 2), To8Bit(raw, i + 4), To8Bit(raw, i + 6));
                }

                break;
        }
    }

    /// <summary>1、2、4 位灰度：样本从每个字节的高位开始排（第 7.2 节）。</summary>
    private void ConvertPackedGray(ReadOnlySpan<byte> raw, Span<Rgba32> destination)
    {
        var depth = _bitDepth;
        var mask = (1 << depth) - 1;
        var scale = 255 / mask;
        var samplesPerByte = 8 / depth;

        for (var x = 0; x < destination.Length; x++)
        {
            var shift = 8 - depth - ((x % samplesPerByte) * depth);
            var sample = (raw[x / samplesPerByte] >> shift) & mask;
            var g = (byte)(sample * scale);
            destination[x] = new Rgba32(g, g, g, sample == _grayKey ? (byte)0 : (byte)255);
        }
    }

    private void ConvertGray8(ReadOnlySpan<byte> raw, Span<Rgba32> destination)
    {
        for (var x = 0; x < destination.Length; x++)
        {
            var g = raw[x];
            destination[x] = new Rgba32(g, g, g, g == _grayKey ? (byte)0 : (byte)255);
        }
    }

    private void ConvertGray16(ReadOnlySpan<byte> raw, Span<Rgba32> destination)
    {
        for (var x = 0; x < destination.Length; x++)
        {
            var sample = BinaryPrimitives.ReadUInt16BigEndian(raw[(x * 2)..]);
            var g = To8Bit(sample);
            destination[x] = new Rgba32(g, g, g, sample == _grayKey ? (byte)0 : (byte)255);
        }
    }

    /// <summary>调色板索引：1、2、4、8 位，低位深同样从高位开始排。</summary>
    private void ConvertIndexed(ReadOnlySpan<byte> raw, Span<Rgba32> destination)
    {
        var palette = _palette;
        if (_bitDepth == 8)
        {
            for (var x = 0; x < destination.Length; x++)
            {
                destination[x] = palette[raw[x]];
            }

            return;
        }

        var depth = _bitDepth;
        var mask = (1 << depth) - 1;
        var samplesPerByte = 8 / depth;
        for (var x = 0; x < destination.Length; x++)
        {
            var shift = 8 - depth - ((x % samplesPerByte) * depth);
            destination[x] = palette[(raw[x / samplesPerByte] >> shift) & mask];
        }
    }

    private void ConvertRgb8(ReadOnlySpan<byte> raw, Span<Rgba32> destination)
    {
        for (var x = 0; x < destination.Length; x++)
        {
            var i = x * 3;
            var r = raw[i];
            var g = raw[i + 1];
            var b = raw[i + 2];
            var transparent = r == _redKey && g == _greenKey && b == _blueKey;
            destination[x] = new Rgba32(r, g, b, transparent ? (byte)0 : (byte)255);
        }
    }

    private void ConvertRgb16(ReadOnlySpan<byte> raw, Span<Rgba32> destination)
    {
        for (var x = 0; x < destination.Length; x++)
        {
            var i = x * 6;
            var r = BinaryPrimitives.ReadUInt16BigEndian(raw[i..]);
            var g = BinaryPrimitives.ReadUInt16BigEndian(raw[(i + 2)..]);
            var b = BinaryPrimitives.ReadUInt16BigEndian(raw[(i + 4)..]);
            var transparent = r == _redKey && g == _greenKey && b == _blueKey;
            destination[x] = new Rgba32(To8Bit(r), To8Bit(g), To8Bit(b), transparent ? (byte)0 : (byte)255);
        }
    }

    private static byte To8Bit(ReadOnlySpan<byte> raw, int offset) => To8Bit(BinaryPrimitives.ReadUInt16BigEndian(raw[offset..]));

    /// <summary>16 位样本四舍五入到 8 位：round(v / 257)，即 (v + 128) / 257。</summary>
    private static byte To8Bit(int sample) => (byte)((sample + 128) / 257);
}
