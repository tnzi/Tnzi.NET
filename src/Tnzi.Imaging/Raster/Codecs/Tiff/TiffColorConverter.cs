namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 把一行样本换算成 <see cref="Rgba32"/>。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>位深换到 8 位：1、2、4 位按 v × 255 / (2^位深 - 1)（整除，结果精确），16 位四舍五入：(v + 128) / 257，
/// 与 libtiff 的 RGBA 接口相同。换算表在构造时按位深一次建好（最多 65536 项）。</item>
/// <item>灰度：黑为 0 直接用，白为 0 先取反（并进同一张灰度表）。调色板：经 ColorMap（见 <see cref="BuildPalette"/>）。
/// CMYK：朴素换算 R = (255 - C)(255 - K) / 255（整除，与 libtiff 一致），不做色彩管理。</item>
/// <item>alpha：非预乘直接用；预乘的在原始位深上还原（c × max / a，四舍五入，夹到 max），再换到 8 位。</item>
/// </list>
/// <para>
/// 两条路径：<see cref="ConvertPacked"/> 直接读解压缓冲区里的一行（交错存储的 8 位样本、1 位灰度 / 调色板，
/// 没有预乘 alpha，这是扫描件、传真与照片的绝大多数），其余情况先由 <see cref="TiffSampleUnpacker"/>
/// 拆成样本再走 <see cref="Convert"/>。两条路径的结果完全相同。
/// </para>
/// <para>
/// 样本值都来自解压缓冲区，不超过 2^位深 - 1，所以换算表与调色板的下标总在范围内（调色板恰有 2^位深 项）。
/// </para>
/// </remarks>
internal sealed class TiffColorConverter
{
    /// <summary>8 位通道的最大值。</summary>
    private const int ByteMax = 255;

    /// <summary>16 位通道的最大值。</summary>
    private const int UInt16Max = 65535;

    /// <summary>16 位到 8 位四舍五入的除数（65535 / 255）。</summary>
    private const int UInt16PerByte = 257;

    private readonly TiffPhotometric _photometric;
    private readonly int _bitsPerSample;
    private readonly int _samplesPerPixel;
    private readonly int _maxValue;
    private readonly TiffAlphaKind _alpha;
    private readonly int _alphaIndex;
    private readonly byte[] _toByte;
    private readonly byte[] _gray;
    private readonly Rgba32[]? _palette;
    private readonly Rgba32[]? _bilevelPatterns;

    /// <summary>
    /// 按布局建换算器。
    /// </summary>
    /// <param name="layout">已校验的布局。</param>
    /// <param name="data">整份文件（调色板从这里读）。</param>
    public TiffColorConverter(TiffImageLayout layout, ReadOnlySpan<byte> data)
    {
        Check.NotNull(layout);

        _photometric = layout.Photometric;
        _bitsPerSample = layout.BitsPerSample;
        _samplesPerPixel = layout.SamplesPerPixel;
        _maxValue = (1 << layout.BitsPerSample) - 1;
        _alpha = layout.Alpha;
        _alphaIndex = layout.ColorSamples;
        _toByte = BuildScale(layout.BitsPerSample);
        _gray = BuildGray(_toByte, _photometric == TiffPhotometric.WhiteIsZero);
        _palette = layout.ColorMap is { } colorMap ? BuildPalette(data, layout.ByteOrder, colorMap, layout.BitsPerSample) : null;

        SupportsPackedRows = layout.Planes == 1
            && _alpha != TiffAlphaKind.Associated
            && (_bitsPerSample == 8 || (_bitsPerSample == 1 && _samplesPerPixel == 1));

        if (_bitsPerSample == 1 && _samplesPerPixel == 1)
        {
            _bilevelPatterns = BuildBilevelPatterns(
                _palette is { } zero ? zero[0] : Gray(_gray[0], ByteMax),
                _palette is { } one ? one[1] : Gray(_gray[1], ByteMax));
        }
    }

    /// <summary>能否直接从解压缓冲区的行换算（<see cref="ConvertPacked"/>）。</summary>
    public bool SupportsPackedRows { get; }

    /// <summary>
    /// 直接换算解压缓冲区里的一行（仅当 <see cref="SupportsPackedRows"/>）。
    /// </summary>
    /// <param name="row">一行，至少 destination.Length 个像素的数据。</param>
    /// <param name="destination">输出像素。</param>
    public void ConvertPacked(ReadOnlySpan<byte> row, Span<Rgba32> destination)
    {
        if (_bitsPerSample == 1)
        {
            ConvertBilevel(row, destination);
            return;
        }

        var spp = _samplesPerPixel;
        var hasAlpha = _alpha != TiffAlphaKind.None;
        var alphaIndex = _alphaIndex;
        switch (_photometric)
        {
            case TiffPhotometric.Rgb:
                for (var x = 0; x < destination.Length; x++)
                {
                    var i = x * spp;
                    destination[x] = new Rgba32(row[i], row[i + 1], row[i + 2], hasAlpha ? row[i + alphaIndex] : (byte)ByteMax);
                }

                break;

            case TiffPhotometric.Palette:
                for (var x = 0; x < destination.Length; x++)
                {
                    var i = x * spp;
                    var color = _palette![row[i]];
                    destination[x] = hasAlpha ? color with { A = row[i + alphaIndex] } : color;
                }

                break;

            case TiffPhotometric.Separated:
                for (var x = 0; x < destination.Length; x++)
                {
                    var i = x * spp;
                    var color = FromCmyk(row[i], row[i + 1], row[i + 2], row[i + 3]);
                    destination[x] = hasAlpha ? color with { A = row[i + alphaIndex] } : color;
                }

                break;

            default:
                var gray = _gray;
                for (var x = 0; x < destination.Length; x++)
                {
                    var i = x * spp;
                    var g = gray[row[i]];
                    destination[x] = new Rgba32(g, g, g, hasAlpha ? row[i + alphaIndex] : (byte)ByteMax);
                }

                break;
        }
    }

    /// <summary>
    /// 换算一行拆好的样本（原始位深）。
    /// </summary>
    /// <param name="samples">destination.Length × SamplesPerPixel 个样本。</param>
    /// <param name="destination">输出像素。</param>
    public void Convert(ReadOnlySpan<ushort> samples, Span<Rgba32> destination)
    {
        var spp = _samplesPerPixel;
        var toByte = _toByte;
        Span<ushort> straight = stackalloc ushort[TiffImageLayout.MaxSamplesPerPixel];

        for (var x = 0; x < destination.Length; x++)
        {
            scoped ReadOnlySpan<ushort> pixel = samples.Slice(x * spp, spp);
            var alpha = (byte)ByteMax;
            if (_alpha != TiffAlphaKind.None)
            {
                var a = pixel[_alphaIndex];
                alpha = toByte[a];
                if (_alpha == TiffAlphaKind.Associated && _photometric != TiffPhotometric.Palette)
                {
                    for (var i = 0; i < _alphaIndex; i++)
                    {
                        straight[i] = Unpremultiply(pixel[i], a);
                    }

                    pixel = straight;
                }
            }

            destination[x] = _photometric switch
            {
                TiffPhotometric.Rgb => new Rgba32(toByte[pixel[0]], toByte[pixel[1]], toByte[pixel[2]], alpha),
                TiffPhotometric.Palette => _palette![pixel[0]] with { A = alpha },
                TiffPhotometric.Separated => FromCmyk(toByte[pixel[0]], toByte[pixel[1]], toByte[pixel[2]], toByte[pixel[3]]) with { A = alpha },
                _ => Gray(_gray[pixel[0]], alpha)
            };
        }
    }

    /// <summary>1 位灰度或调色板：每个字节查一次预先展开的 8 像素图样（高位在前）。</summary>
    private void ConvertBilevel(ReadOnlySpan<byte> row, Span<Rgba32> destination)
    {
        ReadOnlySpan<Rgba32> patterns = _bilevelPatterns;
        var whole = destination.Length / 8;
        for (var i = 0; i < whole; i++)
        {
            patterns.Slice(row[i] * 8, 8).CopyTo(destination.Slice(i * 8, 8));
        }

        var rest = destination.Length - (whole * 8);
        if (rest > 0)
        {
            patterns.Slice(row[whole] * 8, rest).CopyTo(destination[(whole * 8)..]);
        }
    }

    /// <summary>256 个字节值各自展开成的 8 个像素（位 1 是 <paramref name="one"/>，位 0 是 <paramref name="zero"/>）。</summary>
    private static Rgba32[] BuildBilevelPatterns(Rgba32 zero, Rgba32 one)
    {
        var patterns = new Rgba32[256 * 8];
        for (var value = 0; value < 256; value++)
        {
            for (var bit = 0; bit < 8; bit++)
            {
                patterns[(value * 8) + bit] = ((value << bit) & 0x80) != 0 ? one : zero;
            }
        }

        return patterns;
    }

    /// <summary>c × max / a，四舍五入并夹到 max；a = 0 时颜色无意义，取 0。</summary>
    private ushort Unpremultiply(ushort value, ushort alpha)
    {
        if (alpha == 0)
        {
            return 0;
        }

        // 16 位时 value × max 可达 2^32，用 64 位算。
        var straight = (((long)value * _maxValue) + (alpha / 2)) / alpha;
        return (ushort)Math.Min(straight, _maxValue);
    }

    private static Rgba32 Gray(byte value, byte alpha) => new(value, value, value, alpha);

    /// <summary>朴素的 CMYK 到 RGB：每个通道 (255 - 墨量)(255 - K) / 255，整除（与 libtiff 的 RGBA 接口一致）。</summary>
    private static Rgba32 FromCmyk(byte c, byte m, byte y, byte k)
    {
        var white = ByteMax - k;
        return new Rgba32(Ink(c, white), Ink(m, white), Ink(y, white));

        static byte Ink(byte ink, int white) => (byte)((ByteMax - ink) * white / ByteMax);
    }

    /// <summary>原始位深到 8 位的换算表。</summary>
    private static byte[] BuildScale(int bitsPerSample)
    {
        var max = (1 << bitsPerSample) - 1;
        var table = new byte[max + 1];
        for (var v = 0; v <= max; v++)
        {
            table[v] = bitsPerSample == 16
                ? (byte)((v + (UInt16PerByte / 2)) / UInt16PerByte)
                : (byte)(v * ByteMax / max);
        }

        return table;
    }

    /// <summary>灰度表：黑为 0 就是换算表本身，白为 0 是倒过来的换算表。</summary>
    private static byte[] BuildGray(byte[] toByte, bool whiteIsZero)
    {
        if (!whiteIsZero)
        {
            return toByte;
        }

        var max = toByte.Length - 1;
        var table = new byte[toByte.Length];
        for (var v = 0; v <= max; v++)
        {
            table[v] = toByte[max - v];
        }

        return table;
    }

    /// <summary>
    /// ColorMap 换成调色板：3 × 2^位深 个 16 位值，先红、再绿、再蓝。
    /// </summary>
    /// <remarks>
    /// 16 位值取高字节（与 libtiff 的 RGBA 接口和 Pillow 一致）：写入器把 8 位颜色 v 存成 v × 257 或 v &lt;&lt; 8 的都有，
    /// 取高字节对两者都还原出 v，四舍五入则会把 v &lt;&lt; 8 的 255 读成 254。
    /// 所有值都不超过 255 时按旧式的 8 位调色板解释（有写入器这样写，libtiff 同样兼容）。
    /// </remarks>
    private static Rgba32[] BuildPalette(ReadOnlySpan<byte> data, TiffByteOrder order, TiffField colorMap, int bitsPerSample)
    {
        var entries = 1 << bitsPerSample;
        var eightBit = true;
        for (var i = 0; i < entries * 3; i++)
        {
            if (colorMap.ReadUInt(data, order, i) > ByteMax)
            {
                eightBit = false;
                break;
            }
        }

        var palette = new Rgba32[entries];
        for (var i = 0; i < entries; i++)
        {
            palette[i] = new Rgba32(
                Channel(colorMap.ReadUInt(data, order, i)),
                Channel(colorMap.ReadUInt(data, order, entries + i)),
                Channel(colorMap.ReadUInt(data, order, (2 * entries) + i)));
        }

        return palette;

        byte Channel(uint value) => eightBit ? (byte)value : (byte)(Math.Min(value, UInt16Max) >> 8);
    }
}
