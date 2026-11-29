namespace Tnzi.Imaging.Raster.Codecs.Bmp;

/// <summary>
/// BMP 解码器：1 / 4 / 8 位索引、16 / 32 位掩码、24 位 BGR，不压缩或 RLE4 / RLE8。
/// </summary>
/// <remarks>
/// <para>
/// 口径：
/// </para>
/// <list type="bullet">
/// <item>越过调色板的索引按<b>不透明黑色</b>显示，而不是拒绝整张图：调色板总是一张 256 项、默认黑色的表，
/// 这样任何索引都落在表内，解码路径上没有一处需要按文件内容判断边界。</item>
/// <item>alpha：40 字节头的 32 位 BI_RGB 最高字节是保留字节，不是 alpha，像素不透明；
/// V3 起的头里的 alpha 掩码不论压缩方式都生效，BI_ALPHABITFIELDS 的 alpha 掩码同样生效；alpha 掩码为 0 时不透明。
/// alpha 值按原样使用，全为 0 就是全透明。</item>
/// <item>RLE 图里从未被指令写到的像素（位移指令跳过的区域、提前结束的图）是不透明黑色。</item>
/// <item>不压缩的像素数据比宽高要求的短就是截断，按损坏处理；最后一行可以缺行尾的 4 字节对齐补位。</item>
/// </list>
/// <para>
/// 安全上：尺寸读到就过 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>；行跨度按 long 计算后才与数据长度比较；
/// 调色板与像素数据的偏移都在 <see cref="BmpHeader"/> 里与文件长度比较过（ImageSharp 3.2.0 回补的「BMP 元数据分配」一类）。
/// </para>
/// <para>
/// 以上取舍都以 Chromium 为准，解出的像素与浏览器里看到的相同（遮挡编辑按浏览器里的画面框选坐标）。
/// Chromium 的 BMP 解码是 Skia 的 <c>SkBmpRustDecoder</c>（基于 image-rs 的 BMP 解码器），每一条都在 Chromium 156 里逐像素对照过。
/// </para>
/// </remarks>
internal sealed class BmpDecoder : IImageDecoder
{
    /// <summary>共享实例（无状态，可并发使用）。</summary>
    public static readonly BmpDecoder Instance = new();

    /// <summary>调色板表的固定大小：8 位索引的全部取值。</summary>
    private const int PaletteCapacity = 256;

    /// <summary>每行补齐到 4 字节（32 位）边界。</summary>
    private const int RowAlignmentBits = 32;

    private BmpDecoder()
    {
    }

    /// <inheritdoc />
    public ImageFormatInfo Format { get; } = new("BMP", "image/bmp", ".bmp");

    /// <summary>文件头签名 "BM"（Windows 位图；OS/2 的 BA / CI / CP / IC / PT 不支持）。</summary>
    private static ReadOnlySpan<byte> Signature => "BM"u8;

    /// <inheritdoc />
    public bool IsMatch(ReadOnlySpan<byte> header) => header.StartsWith(Signature);

    /// <inheritdoc />
    public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options)
    {
        var header = ReadHeader(data);
        return new ImageInfo(Format, header.Width, header.Height);
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        Check.NotNull(options);

        var header = ReadHeader(data);
        options.EnsureWithinLimit(header.Width, header.Height);

        var palette = ReadPalette(data, header);
        var source = data[header.PixelOffset..];

        if (header.Compression is BmpCompression.Rle4 or BmpCompression.Rle8)
        {
            var decoded = GC.AllocateUninitializedArray<Rgba32>(header.Width * header.Height);
            decoded.AsSpan().Fill(Rgba32.Black);
            BmpRleDecoder.Decode(source, header.Width, header.Height, palette, header.Compression == BmpCompression.Rle4, decoded, cancellationToken);
            return new RasterImage(header.Width, header.Height, decoded);
        }

        return DecodeUncompressed(source, header, palette, cancellationToken);
    }

    private BmpHeader ReadHeader(ReadOnlySpan<byte> data)
    {
        if (!IsMatch(data))
        {
            throw new UnknownImageFormatException("The data does not start with the BMP signature.");
        }

        return BmpHeader.Parse(data);
    }

    /// <summary>
    /// 读调色板：BGR(+保留) 排列，alpha 一律不透明；表总是 256 项，没写到的项是不透明黑色。
    /// </summary>
    private static Rgba32[] ReadPalette(ReadOnlySpan<byte> data, BmpHeader header)
    {
        var palette = new Rgba32[PaletteCapacity];
        palette.AsSpan().Fill(Rgba32.Black);

        var entries = data.Slice(header.PaletteOffset, header.PaletteEntries * header.PaletteEntryLength);
        for (var i = 0; i < header.PaletteEntries; i++)
        {
            var entry = entries[(i * header.PaletteEntryLength)..];
            palette[i] = new Rgba32(entry[2], entry[1], entry[0]);
        }

        return palette;
    }

    /// <summary>
    /// 不压缩的像素数据：每行补齐到 4 字节，默认自下而上。
    /// </summary>
    private static RasterImage DecodeUncompressed(ReadOnlySpan<byte> source, BmpHeader header, Rgba32[] palette, CancellationToken cancellationToken)
    {
        var width = header.Width;
        var height = header.Height;
        var rowBytes = (((long)width * header.BitCount) + 7) / 8;
        var stride = (((long)width * header.BitCount) + RowAlignmentBits - 1) / RowAlignmentBits * 4;

        // 最后一行允许缺掉补位；按 long 比较，宽高的乘积放不进 int 也不会绕回
        var required = (stride * (height - 1)) + rowBytes;
        if (required > source.Length)
        {
            throw new InvalidImageContentException($"The BMP pixel data is {source.Length} bytes but a {width}x{height} image at {header.BitCount} bits per pixel needs {required}.");
        }

        var pixels = new Rgba32[(long)width * height];
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = source.Slice((int)(stride * row), (int)rowBytes);
            var y = header.TopDown ? row : height - 1 - row;
            DecodeRow(line, header, palette, pixels.AsSpan(y * width, width));
        }

        return new RasterImage(width, height, pixels);
    }

    /// <summary>按位深换算一行。</summary>
    private static void DecodeRow(ReadOnlySpan<byte> line, BmpHeader header, Rgba32[] palette, Span<Rgba32> destination)
    {
        switch (header.BitCount)
        {
            case 1:
            case 4:
            case 8:
                DecodeIndexedRow(line, header.BitCount, palette, destination);
                break;

            case 24:
                for (var x = 0; x < destination.Length; x++)
                {
                    var i = x * 3;
                    destination[x] = new Rgba32(line[i + 2], line[i + 1], line[i]);
                }

                break;

            case 16:
                for (var x = 0; x < destination.Length; x++)
                {
                    destination[x] = Unpack(BinaryPrimitives.ReadUInt16LittleEndian(line[(x * 2)..]), header);
                }

                break;

            default:
                for (var x = 0; x < destination.Length; x++)
                {
                    destination[x] = Unpack(BinaryPrimitives.ReadUInt32LittleEndian(line[(x * 4)..]), header);
                }

                break;
        }
    }

    /// <summary>1 / 4 / 8 位索引，像素从每个字节的高位开始排。</summary>
    private static void DecodeIndexedRow(ReadOnlySpan<byte> line, int bitCount, Rgba32[] palette, Span<Rgba32> destination)
    {
        if (bitCount == 8)
        {
            for (var x = 0; x < destination.Length; x++)
            {
                destination[x] = palette[line[x]];
            }

            return;
        }

        var mask = (1 << bitCount) - 1;
        var perByte = 8 / bitCount;
        for (var x = 0; x < destination.Length; x++)
        {
            var shift = 8 - bitCount - ((x % perByte) * bitCount);
            destination[x] = palette[(line[x / perByte] >> shift) & mask];
        }
    }

    /// <summary>按掩码拆出一个 16 / 32 位像素的通道；没有 alpha 掩码时不透明。</summary>
    private static Rgba32 Unpack(uint pixel, BmpHeader header) => new(
        header.Red.Extract(pixel),
        header.Green.Extract(pixel),
        header.Blue.Extract(pixel),
        header.Alpha.IsPresent ? header.Alpha.Extract(pixel) : (byte)255);
}
