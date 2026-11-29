namespace Tnzi.Imaging.Raster.Codecs.Gif;

/// <summary>
/// GIF 解码器（GIF87a 与 GIF89a）：只解第一幅图像，画在透明画布上。
/// </summary>
/// <remarks>
/// <para>
/// 口径与 Chromium（Skia 的 GIF 解码，基于 Wuffs 的 <c>std/gif/decode_gif.wuffs</c>）一致，解出的像素与浏览器里看到的相同：
/// </para>
/// <list type="bullet">
/// <item>画布是逻辑屏幕，放不下第一帧时扩大到帧的右边界 / 下边界；屏幕写成 0 时就是帧的边界。背景色索引不用，背景透明。</item>
/// <item>颜色表：局部表优先，否则全局表；表外的索引是<b>不透明黑色</b>（Wuffs 把颜色表其余的项填成不透明黑色），
/// 两张表都没有时所有索引都是不透明黑色。等于图形控制扩展给出的透明索引的像素透明。</item>
/// <item>扩展块（图形控制、注释、应用、纯文本）只读第一幅图像之前的那些，沿子块链跳过；
/// 最后一个图形控制扩展的透明索引作用于第一幅图像，中间隔着纯文本扩展也一样（规范说纯文本扩展会消耗它，
/// 但浏览器不渲染纯文本扩展，透明索引照样落在图像上）。动画的其余帧不解析。</item>
/// <item>LZW 数据在结束码之前用完时，没写到的像素透明（见 <see cref="GifLzwDecoder"/>）；第一幅图像之前的结构截断则是损坏。</item>
/// </list>
/// <para>
/// 安全上：画布（包括为容纳帧而扩大后的画布）在分配前过 <see cref="ImageDecodeOptions.EnsureWithinLimit"/>。
/// 帧总在画布之内，所以 LZW 解出的每个像素都落在已经通过上限检查的画布上，解码工作量不会超过画布的像素数。
/// </para>
/// </remarks>
internal sealed class GifDecoder : IImageDecoder
{
    /// <summary>共享实例（无状态，可并发使用）。</summary>
    public static readonly GifDecoder Instance = new();

    /// <summary>签名与版本："GIF87a" 或 "GIF89a"（第 17 节）。</summary>
    private const int HeaderLength = 6;

    /// <summary>逻辑屏幕描述符的长度（第 18 节）。</summary>
    private const int ScreenDescriptorLength = 7;

    /// <summary>图像描述符（不含 0x2C 分隔符）的长度（第 20 节）。</summary>
    private const int ImageDescriptorLength = 9;

    /// <summary>扩展块引导字节（第 23-26 节）。</summary>
    private const byte ExtensionIntroducer = 0x21;

    /// <summary>图像分隔符（第 20 节）。</summary>
    private const byte ImageSeparator = 0x2C;

    /// <summary>结束符（第 27 节）。</summary>
    private const byte Trailer = 0x3B;

    /// <summary>图形控制扩展的标签（第 23 节）。</summary>
    private const byte GraphicControlLabel = 0xF9;

    /// <summary>图形控制扩展的数据长度：标志、两字节延时、透明索引。</summary>
    private const int GraphicControlLength = 4;

    /// <summary>颜色表标志位（屏幕描述符与图像描述符的打包字段）。</summary>
    private const byte ColorTableFlag = 0x80;

    /// <summary>隔行标志位（图像描述符的打包字段）。</summary>
    private const byte InterlaceFlag = 0x40;

    /// <summary>颜色表大小字段：项数 = 2^(值 + 1)。</summary>
    private const byte ColorTableSizeMask = 0x07;

    /// <summary>LZW 最小码长的合法范围（附录 F：2 到 8）。</summary>
    private const int MinCodeSizeLower = 2, MinCodeSizeUpper = 8;

    /// <summary>颜色表最多 256 项，按索引查表的表总是这么大。</summary>
    private const int PaletteCapacity = 256;

    private GifDecoder()
    {
    }

    /// <inheritdoc />
    public ImageFormatInfo Format { get; } = new("GIF", "image/gif", ".gif");

    private static ReadOnlySpan<byte> Signature87 => "GIF87a"u8;

    private static ReadOnlySpan<byte> Signature89 => "GIF89a"u8;

    /// <inheritdoc />
    public bool IsMatch(ReadOnlySpan<byte> header) => header.StartsWith(Signature87) || header.StartsWith(Signature89);

    /// <inheritdoc />
    /// <remarks>画布尺寸取决于第一帧的位置，所以要走到第一幅图像的描述符（跳过它之前的扩展块，不读像素数据）。</remarks>
    public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options)
    {
        var (screenWidth, screenHeight) = ReadScreen(data);
        var frame = ReadFirstImage(data);
        var (width, height) = CanvasSize(screenWidth, screenHeight, frame);
        if (width == 0 || height == 0)
        {
            throw new InvalidImageContentException($"The GIF image declares a size of {width}x{height}.");
        }

        return new ImageInfo(Format, width, height);
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken)
    {
        Check.NotNull(options);

        var (screenWidth, screenHeight) = ReadScreen(data);
        var frame = ReadFirstImage(data);
        var (width, height) = CanvasSize(screenWidth, screenHeight, frame);
        options.EnsureWithinLimit(width, height);

        var canvas = new Rgba32[(long)width * height];
        if (frame.Width > 0 && frame.Height > 0)
        {
            var writer = new GifFrameWriter(canvas, width, height, frame, BuildPalette(data, frame));
            GifLzwDecoder.Decode(data, frame.DataOffset, frame.MinimumCodeSize, frame.Width, frame.Height, writer, cancellationToken);
        }

        return new RasterImage(width, height, canvas);
    }

    /// <summary>确认签名，读逻辑屏幕的宽高。</summary>
    private (int Width, int Height) ReadScreen(ReadOnlySpan<byte> data)
    {
        if (!IsMatch(data))
        {
            throw new UnknownImageFormatException("The data does not start with a GIF87a or GIF89a signature.");
        }

        if (data.Length < HeaderLength + ScreenDescriptorLength)
        {
            throw new InvalidImageContentException("The GIF file ends inside its logical screen descriptor.");
        }

        return (BinaryPrimitives.ReadUInt16LittleEndian(data[HeaderLength..]), BinaryPrimitives.ReadUInt16LittleEndian(data[(HeaderLength + 2)..]));
    }

    /// <summary>
    /// 画布：逻辑屏幕，放不下第一帧时扩大到帧的右边界 / 下边界（Chromium、Pillow、ImageMagick 都这样显示）。
    /// 屏幕尺寸为 0 的情况因此自然落到帧的边界上。
    /// </summary>
    private static (int Width, int Height) CanvasSize(int screenWidth, int screenHeight, GifImageDescriptor frame) =>
        (Math.Max(screenWidth, frame.Left + frame.Width), Math.Max(screenHeight, frame.Top + frame.Height));

    /// <summary>
    /// 从全局颜色表之后开始走块，直到第一幅图像的描述符；跳过扩展块，记下最后一个图形控制扩展的透明索引。
    /// </summary>
    /// <remarks>每一步位置至少前进一个字节，越界即抛出，所以循环次数不超过输入长度。</remarks>
    private static GifImageDescriptor ReadFirstImage(ReadOnlySpan<byte> data)
    {
        var packed = data[HeaderLength + 4];
        var position = HeaderLength + ScreenDescriptorLength;
        var globalTableOffset = -1;
        var globalTableEntries = 0;
        if ((packed & ColorTableFlag) != 0)
        {
            globalTableEntries = 2 << (packed & ColorTableSizeMask);
            globalTableOffset = position;
            position = Advance(data, position, globalTableEntries * 3, "global color table");
        }

        var transparentIndex = -1;
        while (true)
        {
            if (position >= data.Length)
            {
                throw new InvalidImageContentException("The GIF file ends before its first image.");
            }

            var introducer = data[position++];
            switch (introducer)
            {
                case ExtensionIntroducer:
                    if (position >= data.Length)
                    {
                        throw new InvalidImageContentException("The GIF file ends inside an extension block.");
                    }

                    var label = data[position++];
                    if (label == GraphicControlLabel)
                    {
                        transparentIndex = ReadTransparentIndex(data, position);
                    }

                    position = SkipSubBlocks(data, position);
                    break;

                case ImageSeparator:
                    return ReadImageDescriptor(data, position, globalTableOffset, globalTableEntries, transparentIndex);

                case Trailer:
                    throw new InvalidImageContentException("The GIF file contains no image.");

                default:
                    throw new InvalidImageContentException($"The GIF file contains the unknown block type 0x{introducer:X2}.");
            }
        }
    }

    /// <summary>图形控制扩展的第一个子块：长度 4，标志的最低位表示透明索引有效（第 23 节）。</summary>
    private static int ReadTransparentIndex(ReadOnlySpan<byte> data, int position)
    {
        if (position + GraphicControlLength >= data.Length || data[position] < GraphicControlLength)
        {
            return -1;
        }

        var flags = data[position + 1];
        return (flags & 0x01) != 0 ? data[position + 4] : -1;
    }

    /// <summary>读图像描述符、局部颜色表与 LZW 最小码长。</summary>
    private static GifImageDescriptor ReadImageDescriptor(ReadOnlySpan<byte> data, int position, int globalTableOffset, int globalTableEntries, int transparentIndex)
    {
        if (position + ImageDescriptorLength > data.Length)
        {
            throw new InvalidImageContentException("The GIF file ends inside an image descriptor.");
        }

        var descriptor = data.Slice(position, ImageDescriptorLength);
        var packed = descriptor[8];
        position += ImageDescriptorLength;

        var tableOffset = globalTableOffset;
        var tableEntries = globalTableEntries;
        if ((packed & ColorTableFlag) != 0)
        {
            tableEntries = 2 << (packed & ColorTableSizeMask);
            tableOffset = position;
            position = Advance(data, position, tableEntries * 3, "local color table");
        }

        if (position >= data.Length)
        {
            throw new InvalidImageContentException("The GIF file ends before the image data.");
        }

        var minimumCodeSize = data[position];
        if (minimumCodeSize is < MinCodeSizeLower or > MinCodeSizeUpper)
        {
            throw new InvalidImageContentException($"The GIF image declares an LZW minimum code size of {minimumCodeSize}; only 2-8 are valid.");
        }

        return new GifImageDescriptor(
            BinaryPrimitives.ReadUInt16LittleEndian(descriptor),
            BinaryPrimitives.ReadUInt16LittleEndian(descriptor[2..]),
            BinaryPrimitives.ReadUInt16LittleEndian(descriptor[4..]),
            BinaryPrimitives.ReadUInt16LittleEndian(descriptor[6..]),
            (packed & InterlaceFlag) != 0,
            tableOffset,
            tableEntries,
            transparentIndex,
            minimumCodeSize,
            position + 1);
    }

    /// <summary>
    /// 跳过一条子块链（长度字节 + 数据，长度 0 结束），返回结束符之后的位置。
    /// </summary>
    private static int SkipSubBlocks(ReadOnlySpan<byte> data, int position)
    {
        while (true)
        {
            if (position >= data.Length)
            {
                throw new InvalidImageContentException("The GIF file ends inside an extension block.");
            }

            var size = data[position++];
            if (size == 0)
            {
                return position;
            }

            position = Advance(data, position, size, "extension block");
        }
    }

    /// <summary>前进 <paramref name="count"/> 个字节，跑出文件末尾就是截断。</summary>
    private static int Advance(ReadOnlySpan<byte> data, int position, int count, string what)
    {
        if (count > data.Length - position)
        {
            throw new InvalidImageContentException($"The GIF file ends inside its {what}.");
        }

        return position + count;
    }

    /// <summary>
    /// 256 项的查色表：颜色表里的项照抄，其余的项不透明黑色（没有颜色表时全部如此），透明索引透明。
    /// </summary>
    private static Rgba32[] BuildPalette(ReadOnlySpan<byte> data, GifImageDescriptor frame)
    {
        var palette = new Rgba32[PaletteCapacity];
        palette.AsSpan().Fill(Rgba32.Black);
        if (frame.ColorTableOffset >= 0)
        {
            var table = data.Slice(frame.ColorTableOffset, frame.ColorTableEntries * 3);
            for (var i = 0; i < frame.ColorTableEntries; i++)
            {
                palette[i] = new Rgba32(table[i * 3], table[(i * 3) + 1], table[(i * 3) + 2]);
            }
        }

        if (frame.TransparentIndex >= 0)
        {
            palette[frame.TransparentIndex] = Rgba32.Transparent;
        }

        return palette;
    }
}
