namespace Tnzi.Imaging.Raster.Codecs.Bmp;

/// <summary>
/// 校验过的 BMP 文件头与信息头：尺寸、位深、压缩方式、通道掩码、调色板与像素数据的位置。
/// </summary>
/// <remarks>
/// <para>
/// 支持的信息头：12 字节的 BITMAPCOREHEADER（OS/2 1.x），40 字节的 BITMAPINFOHEADER，
/// 52 / 56 字节的 V2 / V3（Adobe 扩展，掩码在头里），108 字节的 V4、124 字节的 V5，
/// 以及 64 字节的 OS/2 2.x BITMAPINFOHEADER2（前 40 字节与 BITMAPINFOHEADER 相同；压缩值 3、4 在这里是
/// Huffman 1D 与 RLE24，不支持，也就没有掩码）。16 字节的短 OS/2 2.x 头及其它长度不支持。
/// V4 / V5 的色彩空间、端点与 ICC 字段不读：本包输出的就是 sRGB 像素。
/// </para>
/// <para>
/// 与 Chromium 一致的宽容：biClrUsed 超过 2^位深 时按 2^位深 算（多出的项永远索引不到）；超出像素位数的掩码位裁掉。
/// </para>
/// <para>
/// 这里给出的每一个偏移与长度都已经与文件长度比较过，解码器可以直接切片。
/// </para>
/// </remarks>
internal sealed record BmpHeader
{
    /// <summary>BITMAPFILEHEADER 的长度。</summary>
    public const int FileHeaderLength = 14;

    /// <summary>BITMAPCOREHEADER（OS/2 1.x）。</summary>
    public const int CoreHeaderLength = 12;

    /// <summary>BITMAPINFOHEADER。</summary>
    public const int InfoHeaderLength = 40;

    /// <summary>BITMAPV2INFOHEADER（RGB 掩码在头里）。</summary>
    public const int V2HeaderLength = 52;

    /// <summary>BITMAPV3INFOHEADER（RGBA 掩码在头里）。</summary>
    public const int V3HeaderLength = 56;

    /// <summary>BITMAPV4HEADER。</summary>
    public const int V4HeaderLength = 108;

    /// <summary>BITMAPV5HEADER。</summary>
    public const int V5HeaderLength = 124;

    /// <summary>OS/2 2.x 的 BITMAPINFOHEADER2（完整长度）。</summary>
    public const int Os2V2HeaderLength = 64;

    /// <summary>OS/2 2.x 的压缩值 3：Huffman 1D（不是 BI_BITFIELDS）。</summary>
    private const uint Os2Huffman1D = 3;

    /// <summary>OS/2 2.x 的压缩值 4：RLE24（不是 BI_JPEG）。</summary>
    private const uint Os2Rle24 = 4;

    /// <summary>信息头长度字段所在的偏移（紧跟文件头）。</summary>
    private const int HeaderSizeOffset = FileHeaderLength;

    /// <summary>文件头里像素数据偏移（bfOffBits）的位置。</summary>
    private const int PixelOffsetField = 10;

    /// <summary>R、G、B、A 掩码在文件里的偏移：40 字节头之后紧跟，V2 起就在头里，位置相同。</summary>
    private const int MaskOffset = FileHeaderLength + InfoHeaderLength;

    /// <summary>BI_BITFIELDS 跟在 40 字节头之后的三个掩码。</summary>
    private const int RgbMaskBytes = 12;

    /// <summary>BI_ALPHABITFIELDS 跟在 40 字节头之后的四个掩码。</summary>
    private const int RgbaMaskBytes = 16;

    /// <summary>BI_RGB 的 16 位像素是 5-5-5（最高位不用）。</summary>
    private const uint Default16Red = 0x7C00, Default16Green = 0x03E0, Default16Blue = 0x001F;

    /// <summary>BI_RGB 的 32 位像素是 8-8-8，最高字节不用（不是 alpha）。</summary>
    private const uint Default32Red = 0x00FF0000, Default32Green = 0x0000FF00, Default32Blue = 0x000000FF;

    /// <summary>调色板项数上限的指数：8 位索引最多 256 项。</summary>
    private const int MaxIndexedBitCount = 8;

    private BmpHeader()
    {
    }

    /// <summary>宽度（像素）。</summary>
    public int Width { get; private init; }

    /// <summary>高度（像素，取绝对值之后）。</summary>
    public int Height { get; private init; }

    /// <summary>是否自上而下存储（信息头里的高度为负）。默认是自下而上。</summary>
    public bool TopDown { get; private init; }

    /// <summary>每像素位数：1、4、8、16、24、32。</summary>
    public int BitCount { get; private init; }

    /// <summary>压缩方式。</summary>
    public BmpCompression Compression { get; private init; }

    /// <summary>调色板在文件里的偏移。</summary>
    public int PaletteOffset { get; private init; }

    /// <summary>调色板的项数（已按位深与可用空间收紧）；无调色板时为 0。</summary>
    public int PaletteEntries { get; private init; }

    /// <summary>调色板每项的字节数：core 头 3（RGBTRIPLE），其余 4（RGBQUAD）。</summary>
    public int PaletteEntryLength { get; private init; }

    /// <summary>像素数据在文件里的偏移。</summary>
    public int PixelOffset { get; private init; }

    /// <summary>红色通道掩码（仅 16 / 32 位）。</summary>
    public BmpChannelMask Red { get; private init; }

    /// <summary>绿色通道掩码（仅 16 / 32 位）。</summary>
    public BmpChannelMask Green { get; private init; }

    /// <summary>蓝色通道掩码（仅 16 / 32 位）。</summary>
    public BmpChannelMask Blue { get; private init; }

    /// <summary>alpha 掩码（仅 16 / 32 位）；不存在时像素不透明。</summary>
    public BmpChannelMask Alpha { get; private init; }

    /// <summary>
    /// 解析并校验文件头与信息头。
    /// </summary>
    /// <param name="data">整份文件（调用方已确认 "BM" 签名）。</param>
    /// <exception cref="UnknownImageFormatException">信息头长度、位深组合或压缩方式不支持。</exception>
    /// <exception cref="InvalidImageContentException">截断、尺寸非法、偏移越界、掩码非法。</exception>
    public static BmpHeader Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < FileHeaderLength + sizeof(uint))
        {
            throw new InvalidImageContentException("The BMP file is too short to hold its headers.");
        }

        var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(data[HeaderSizeOffset..]);
        if (headerSize is not (CoreHeaderLength or InfoHeaderLength or V2HeaderLength or V3HeaderLength or V4HeaderLength or V5HeaderLength or Os2V2HeaderLength))
        {
            throw new UnknownImageFormatException($"BMP information headers of {headerSize} bytes are not supported.");
        }

        if (data.Length < FileHeaderLength + headerSize)
        {
            throw new InvalidImageContentException("The BMP file is too short to hold its headers.");
        }

        var info = data[FileHeaderLength..];
        return headerSize == CoreHeaderLength ? ParseCore(data, info) : ParseInfo(data, info, (int)headerSize);
    }

    /// <summary>BITMAPCOREHEADER：16 位无符号宽高，没有压缩与掩码，调色板项 3 字节，总是自下而上。</summary>
    private static BmpHeader ParseCore(ReadOnlySpan<byte> data, ReadOnlySpan<byte> info)
    {
        var width = BinaryPrimitives.ReadUInt16LittleEndian(info[4..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(info[6..]);
        var bitCount = BinaryPrimitives.ReadUInt16LittleEndian(info[10..]);
        if (width == 0 || height == 0)
        {
            throw new InvalidImageContentException($"The BMP image declares a size of {width}x{height}.");
        }

        ValidateBitCount(bitCount);
        var (red, green, blue, alpha) = DefaultMasks(bitCount);
        var paletteOffset = FileHeaderLength + CoreHeaderLength;
        var (pixelOffset, paletteEntries) = ResolveLayout(data, bitCount, 0, paletteOffset, 3);

        return new BmpHeader
        {
            Width = width,
            Height = height,
            TopDown = false,
            BitCount = bitCount,
            Compression = BmpCompression.Rgb,
            PaletteOffset = paletteOffset,
            PaletteEntryLength = 3,
            PaletteEntries = paletteEntries,
            PixelOffset = pixelOffset,
            Red = red,
            Green = green,
            Blue = blue,
            Alpha = alpha
        };
    }

    /// <summary>BITMAPINFOHEADER 及其 V2-V5 扩展。</summary>
    private static BmpHeader ParseInfo(ReadOnlySpan<byte> data, ReadOnlySpan<byte> info, int headerSize)
    {
        var width = BinaryPrimitives.ReadInt32LittleEndian(info[4..]);
        var rawHeight = BinaryPrimitives.ReadInt32LittleEndian(info[8..]);
        var bitCount = BinaryPrimitives.ReadUInt16LittleEndian(info[14..]);
        var compressionValue = BinaryPrimitives.ReadUInt32LittleEndian(info[16..]);
        var colorsUsed = BinaryPrimitives.ReadUInt32LittleEndian(info[32..]);

        // int.MinValue 取不了绝对值；负的宽度没有定义
        if (width <= 0 || rawHeight == 0 || rawHeight == int.MinValue)
        {
            throw new InvalidImageContentException($"The BMP image declares a size of {width}x{rawHeight}.");
        }

        ValidateBitCount(bitCount);
        // OS/2 2.x 只定义了 0-4，其中 3、4 的含义与 Windows 不同（Huffman 1D、RLE24），都不支持；掩码在 OS/2 里不存在
        if (headerSize == Os2V2HeaderLength && compressionValue > (uint)BmpCompression.Rle4)
        {
            var name = compressionValue switch { Os2Huffman1D => "Huffman 1D", Os2Rle24 => "RLE24", _ => compressionValue.ToString() };
            throw new UnknownImageFormatException($"OS/2 BMP compression {name} is not supported.");
        }

        var compression = (BmpCompression)compressionValue;
        ValidateCompression(compression, bitCount);

        var topDown = rawHeight < 0;
        if (topDown && compression is BmpCompression.Rle4 or BmpCompression.Rle8)
        {
            throw new InvalidImageContentException("A run-length encoded BMP image cannot be stored top-down.");
        }

        var maskBytes = compression switch
        {
            BmpCompression.BitFields => RgbMaskBytes,
            BmpCompression.AlphaBitFields => RgbaMaskBytes,
            _ => 0
        };

        var masksEnd = MaskOffset + maskBytes;
        if (data.Length < masksEnd)
        {
            throw new InvalidImageContentException("The BMP file is too short to hold its channel masks.");
        }

        // R/G/B 掩码只在 BITFIELDS 类压缩下有效；V3 起头里的 alpha 掩码则不论压缩方式都生效（Chromium 如此显示），
        // BI_ALPHABITFIELDS 的 alpha 掩码跟在 40 字节头之后。OS/2 2.x 头的同一位置是别的字段。
        var (red, green, blue, alpha) = maskBytes == 0 ? DefaultMasks(bitCount) : ReadRgbMasks(data, bitCount);
        var alphaInHeader = headerSize >= V3HeaderLength && headerSize != Os2V2HeaderLength;
        if (bitCount is 16 or 32 && (alphaInHeader || compression == BmpCompression.AlphaBitFields))
        {
            alpha = BmpChannelMask.Create(BinaryPrimitives.ReadUInt32LittleEndian(data[(MaskOffset + 12)..]), bitCount);
        }

        EnsureMasksDoNotOverlap(red, green, blue, alpha);

        var paletteOffset = Math.Max(FileHeaderLength + headerSize, masksEnd);
        var (pixelOffset, paletteEntries) = ResolveLayout(data, bitCount, colorsUsed, paletteOffset, 4);

        return new BmpHeader
        {
            Width = width,
            Height = Math.Abs(rawHeight),
            TopDown = topDown,
            BitCount = bitCount,
            Compression = compression,
            PaletteOffset = paletteOffset,
            PaletteEntryLength = 4,
            PaletteEntries = paletteEntries,
            PixelOffset = pixelOffset,
            Red = red,
            Green = green,
            Blue = blue,
            Alpha = alpha
        };
    }

    private static void ValidateBitCount(int bitCount)
    {
        if (bitCount is not (1 or 4 or 8 or 16 or 24 or 32))
        {
            throw new UnknownImageFormatException($"BMP images with {bitCount} bits per pixel are not supported.");
        }
    }

    /// <summary>
    /// 压缩方式与位深必须对得上：RLE8 只配 8 位，RLE4 只配 4 位，掩码只配 16 / 32 位。
    /// 打印机用的 JPEG / PNG 内嵌与 CMYK 变体不支持。
    /// </summary>
    private static void ValidateCompression(BmpCompression compression, int bitCount)
    {
        var valid = compression switch
        {
            BmpCompression.Rgb => true,
            BmpCompression.Rle8 => bitCount == 8,
            BmpCompression.Rle4 => bitCount == 4,
            BmpCompression.BitFields or BmpCompression.AlphaBitFields => bitCount is 16 or 32,
            _ => throw new UnknownImageFormatException($"BMP compression {(uint)compression} is not supported.")
        };

        if (!valid)
        {
            throw new InvalidImageContentException($"BMP compression {compression} cannot be used with {bitCount} bits per pixel.");
        }
    }

    /// <summary>BI_RGB 的默认掩码：16 位 5-5-5；32 位 8-8-8 且没有 alpha（最高字节保留，像素不透明）。</summary>
    private static (BmpChannelMask Red, BmpChannelMask Green, BmpChannelMask Blue, BmpChannelMask Alpha) DefaultMasks(int bitCount) => bitCount switch
    {
        16 => (BmpChannelMask.Create(Default16Red, 16), BmpChannelMask.Create(Default16Green, 16), BmpChannelMask.Create(Default16Blue, 16), default),
        32 => (BmpChannelMask.Create(Default32Red, 32), BmpChannelMask.Create(Default32Green, 32), BmpChannelMask.Create(Default32Blue, 32), default),
        _ => default
    };

    private static (BmpChannelMask Red, BmpChannelMask Green, BmpChannelMask Blue, BmpChannelMask Alpha) ReadRgbMasks(ReadOnlySpan<byte> data, int bitCount)
    {
        var masks = data[MaskOffset..];
        var red = BmpChannelMask.Create(BinaryPrimitives.ReadUInt32LittleEndian(masks), bitCount);
        var green = BmpChannelMask.Create(BinaryPrimitives.ReadUInt32LittleEndian(masks[4..]), bitCount);
        var blue = BmpChannelMask.Create(BinaryPrimitives.ReadUInt32LittleEndian(masks[8..]), bitCount);
        return (red, green, blue, default);
    }

    /// <summary>两个通道共用同一位没有定义好的含义，拒绝。</summary>
    private static void EnsureMasksDoNotOverlap(BmpChannelMask red, BmpChannelMask green, BmpChannelMask blue, BmpChannelMask alpha)
    {
        uint seen = 0;
        foreach (var mask in (ReadOnlySpan<uint>)[red.Mask, green.Mask, blue.Mask, alpha.Mask])
        {
            if ((seen & mask) != 0)
            {
                throw new InvalidImageContentException("The BMP channel masks overlap.");
            }

            seen |= mask;
        }
    }

    /// <summary>
    /// 像素数据的偏移与调色板的项数。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 声明的项数（biClrUsed，0 = 2^位深）超过 2^位深 时按 2^位深 算：多出的项永远索引不到，Chromium 照常显示这样的文件。
    /// 声明的项数只用来定位，从不用来分配：调色板总是一张 256 项的表。
    /// </para>
    /// <para>
    /// 像素偏移（bfOffBits）必须落在头（与掩码、调色板起点）之后、文件末尾之前。为 0 的偏移同样拒绝：
    /// Chromium 对这样的文件画出的是一片黑色而不是像素数据，按「下一个字节就是像素」解出来反而与浏览器所见不同。
    /// 不少写入器声明 0 色（满表）却只写了用到的几项、并把像素偏移指在它们后面，
    /// 所以项数再按调色板起点到像素数据之间实际放得下的项数收紧，而不是拒绝；缺掉的项由解码器按「越过调色板的索引」处理。
    /// </para>
    /// </remarks>
    private static (int PixelOffset, int PaletteEntries) ResolveLayout(ReadOnlySpan<byte> data, int bitCount, uint colorsUsed, int paletteOffset, int entryLength)
    {
        var capacity = bitCount > MaxIndexedBitCount ? 0u : 1u << bitCount;
        var declared = colorsUsed == 0 || colorsUsed > capacity ? capacity : colorsUsed;

        long offset = BinaryPrimitives.ReadUInt32LittleEndian(data[PixelOffsetField..]);
        if (offset < paletteOffset || offset >= data.Length)
        {
            throw new InvalidImageContentException($"The BMP pixel data offset {offset} is outside {paletteOffset}..{data.Length - 1}.");
        }

        var available = (uint)((offset - paletteOffset) / entryLength);
        return ((int)offset, (int)Math.Min(declared, available));
    }
}
