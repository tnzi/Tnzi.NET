namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 第一页图像的完整描述：尺寸、样本格式、颜色模型、压缩方式，以及条带或分块的几何，全部已经校验过。
/// </summary>
/// <remarks>
/// <para>
/// 这里是 IFD 里的数字变成「可以用来分配与循环的数字」的唯一地方。
/// 解码阶段的每一个缓冲区大小、每一个循环上界都从这里的属性推出，而不是再去读文件里声明的长度：
/// </para>
/// <list type="bullet">
/// <item>条带 / 分块的解压缓冲区 = 该条带（分块）的行数 × 行字节数（<see cref="SegmentRowBytes"/>），
/// 由已校验的宽高与位深算出，与文件里的 ByteCounts 无关。解压器只往这个缓冲区里写，写满即停。</item>
/// <item>条带数与分块数由几何算出，偏移与字节数数组必须至少有这么多项；多出来的项不读，
/// 不足就是损坏。数组本身不复制，按下标从文件里读（<see cref="TiffField"/>）。</item>
/// <item>分块的网格面积（含边缘分块的填充）与图像面积挂钩（<see cref="MaxTileGridPadding"/>），
/// 一张 1×1 的图配 65535×65535 的分块不会换来 4 GB 的缓冲区或几十亿像素的解压工作。</item>
/// <item>条带 / 分块的个数（各平面合计）与像素数挂钩（<see cref="MinPixelsPerSegment"/>、<see cref="MinSegmentAllowance"/>），
/// 每段的固定开销不会被放大一百万倍。</item>
/// <item>全部工作内存（每个平面一块解压缓冲区等）与输出大小挂钩（<see cref="EnsureWorkingMemoryWithinBudget"/>）：
/// 分平面、16 位、8 个样本、巨大分块叠在一起，也不能让一个几百字节的文件分配几 GB。</item>
/// </list>
/// <para>
/// 不支持的变体（BigTIFF 在文件头处拒绝；JPEG 压缩、浮点样本、YCbCr / CIELab 等颜色模型、
/// 浮点预测器、CCITT 非压缩模式）一律是 <see cref="UnknownImageFormatException"/>，
/// 自相矛盾的标签是 <see cref="InvalidImageContentException"/>。
/// </para>
/// </remarks>
internal sealed class TiffImageLayout
{
    /// <summary>SamplesPerPixel 上限：四个颜色样本（CMYK）加上若干额外样本，真实文件不会更多。</summary>
    public const int MaxSamplesPerPixel = 8;

    /// <summary>
    /// 分块网格面积相对图像面积允许的倍数。边缘分块的填充是正常的（70×46 的图用 64×64 的分块，
    /// 网格是 128×64），但填充不能让解压工作量远远超过输出像素。
    /// </summary>
    public const int MaxTileGridPadding = 4;

    /// <summary>不论图像多小都允许的分块网格面积（一个 2048×2048 的分块），给「小图配大分块」的写入器留余地。</summary>
    public const long MinTileGridAllowance = 2048L * 2048;

    /// <summary>
    /// 不论图像多小都允许的条带 / 分块总数，各平面合计（65536：一行一个条带的 A4 传真、几万行的扫描件都在这之内）。
    /// </summary>
    /// <remarks>
    /// 按全部平面合计而不是按每个平面：每个条带 / 分块的固定开销（解压器初始化等）与它属于哪个平面无关。
    /// 按平面算的话，分平面存储的 8 个样本让下限变成 8 倍，一个 1×65536 的图可以有 52 万个条带，
    /// 全部指向同一段 9 字节的 zlib 数据，一个 1 MB 的文件换来 52 万次解压器初始化。
    /// </remarks>
    public const long MinSegmentAllowance = 65536;

    /// <summary>
    /// 超出 <see cref="MinSegmentAllowance"/> 之后，每个平面里平均每个条带 / 分块至少要有的像素数：
    /// TIFF 6.0 要求分块的宽和高都是 16 的倍数，最小的合法分块就是 16 × 16 = 256 像素。
    /// 挡住的是「每个分块 1 个像素」：每个条带 / 分块都有固定开销（查表、清零、解压器初始化），
    /// 一个 2 MB 的文件能声明一百万个 1×1 的分块。
    /// </summary>
    public const int MinPixelsPerSegment = 256;

    /// <summary>不论图像多小都允许的解码工作内存（32 MiB）：一个 1024×1024、16 位 RGBA 的分块是 8 MiB。</summary>
    public const long MinWorkingMemoryBudget = 32L * 1024 * 1024;

    /// <summary>
    /// 工作内存（解压缓冲区等）相对输出像素缓冲区（宽 × 高 × 4 字节）允许的倍数。
    /// 2 倍容得下单条带的 16 位 RGBA（每像素 8 字节）；分平面存储时每个平面一块完整的分块缓冲区，
    /// 加上 16 位 × 8 个样本与分块填充，一个几百字节的文件曾能换来十几倍于输出的分配。
    /// </summary>
    public const int WorkingMemoryPerOutputByte = 2;

    /// <summary>输出像素缓冲区每像素的字节数（<see cref="Rgba32"/>）。</summary>
    private const int OutputBytesPerPixel = 4;

    /// <summary>传真解码器的两条变化列表：每条 (行宽 + 3) 个 int。</summary>
    private const int CcittBytesPerColumn = 2 * sizeof(int);

    /// <summary>RowsPerStrip 的默认值（TIFF 6.0：2^32 - 1，即整幅图一个条带）。</summary>
    private const uint DefaultRowsPerStrip = uint.MaxValue;

    /// <summary>PlanarConfiguration = 1：样本交错（chunky）。</summary>
    private const uint PlanarContiguous = 1;

    /// <summary>PlanarConfiguration = 2：每个样本一个平面。</summary>
    private const uint PlanarSeparate = 2;

    /// <summary>FillOrder = 2：字节内低位在前。</summary>
    private const uint FillOrderLsbFirst = 2;

    /// <summary>Predictor = 2：水平差分（TIFF 6.0 第 14 节）。</summary>
    private const uint PredictorHorizontal = 2;

    /// <summary>Predictor = 3：浮点预测器（Adobe Technical Note 3），不支持。</summary>
    private const uint PredictorFloatingPoint = 3;

    /// <summary>SampleFormat = 1：无符号整数。</summary>
    private const uint SampleFormatUnsigned = 1;

    /// <summary>SampleFormat = 4：未定义，按无符号整数处理（libtiff 同样如此）。</summary>
    private const uint SampleFormatVoid = 4;

    /// <summary>InkSet = 1：CMYK。</summary>
    private const uint InkSetCmyk = 1;

    /// <summary>T4Options 位 0：二维编码。</summary>
    private const uint T4TwoDimensionalBit = 1;

    /// <summary>T4Options 位 1 / T6Options 位 1：非压缩模式。</summary>
    private const uint CcittUncompressedBit = 2;

    /// <summary>ExtraSamples = 1：预乘 alpha。</summary>
    private const uint ExtraSampleAssociated = 1;

    /// <summary>ExtraSamples = 2：非预乘 alpha。</summary>
    private const uint ExtraSampleUnassociated = 2;

    private TiffImageLayout()
    {
    }

    /// <summary>宽度（像素）。</summary>
    public int Width { get; private init; }

    /// <summary>高度（像素）。</summary>
    public int Height { get; private init; }

    /// <summary>Orientation 标记（1-8；范围外的值由 <see cref="OrientationTransform"/> 按 1 处理）。</summary>
    public int Orientation { get; private init; }

    /// <summary>字节序（16 位样本与预测器按它读写）。</summary>
    public TiffByteOrder ByteOrder { get; private init; }

    /// <summary>每个样本的位数：1、2、4、8 或 16，所有样本相同。</summary>
    public int BitsPerSample { get; private init; }

    /// <summary>每个像素的样本数（颜色样本 + 额外样本）。</summary>
    public int SamplesPerPixel { get; private init; }

    /// <summary>颜色样本数：灰度与调色板 1，RGB 3，CMYK 4。</summary>
    public int ColorSamples { get; private init; }

    /// <summary>alpha 的含义；有 alpha 时它是第 <see cref="ColorSamples"/> 个样本（第一个额外样本）。</summary>
    public TiffAlphaKind Alpha { get; private init; }

    /// <summary>颜色模型。</summary>
    public TiffPhotometric Photometric { get; private init; }

    /// <summary>压缩方式。</summary>
    public TiffCompression Compression { get; private init; }

    /// <summary>是否要撤销水平差分预测（只对 LZW 与 Deflate 生效，与 libtiff 一致）。</summary>
    public bool HorizontalPredictor { get; private init; }

    /// <summary>FillOrder = 2：压缩数据的每个字节要先按位反转。</summary>
    public bool ReverseBitOrder { get; private init; }

    /// <summary>T.4 是否允许二维编码的行（T4Options 位 0）。</summary>
    public bool T4TwoDimensional { get; private init; }

    /// <summary>调色板字段（只在 <see cref="TiffPhotometric.Palette"/> 时有，个数已确认够 3 × 2^位深）。</summary>
    public TiffField? ColorMap { get; private init; }

    /// <summary>是否分块存储。</summary>
    public bool IsTiled { get; private init; }

    /// <summary>每个条带 / 分块解压时的行宽（像素）：条带是图像宽度，分块是 TileWidth。</summary>
    public int SegmentWidth { get; private init; }

    /// <summary>每个条带 / 分块的行数：条带是 RowsPerStrip（不超过图像高度），分块是 TileLength。</summary>
    public int SegmentHeight { get; private init; }

    /// <summary>横向的分块数（条带为 1）。</summary>
    public int SegmentsAcross { get; private init; }

    /// <summary>纵向的条带 / 分块数。</summary>
    public int SegmentsDown { get; private init; }

    /// <summary>平面数：PlanarConfiguration = 2 时是 SamplesPerPixel，否则 1。</summary>
    public int Planes { get; private init; }

    /// <summary>解压缓冲区里一个像素占的位数：交错存储是位深 × 样本数，分平面存储是位深。</summary>
    public int BitsPerBufferPixel { get; private init; }

    /// <summary>解压缓冲区里一行的字节数（行按字节对齐，TIFF 6.0 第 2 节）。</summary>
    public long SegmentRowBytes { get; private init; }

    /// <summary>
    /// 一个完整条带 / 分块解压后的字节数，就是每个平面解压缓冲区的大小；放不进一个数组时是 <see cref="long.MaxValue"/>。
    /// 解码前由 <see cref="EnsureWorkingMemoryWithinBudget"/> 确认（在像素上限检查之后，这样「声明巨大尺寸」先由上限拒绝）。
    /// </summary>
    public long SegmentBytes { get; private init; }

    /// <summary>每个平面的条带 / 分块数。</summary>
    public int SegmentsPerPlane => SegmentsAcross * SegmentsDown;

    /// <summary>每个像素在解压缓冲区里的样本数。</summary>
    public int SamplesPerBufferPixel => Planes == 1 ? SamplesPerPixel : 1;

    /// <summary>
    /// 解码要分配的工作内存（字节，饱和到 <see cref="long.MaxValue"/>）：每个平面一块解压缓冲区、一行样本、传真解码的变化列表。
    /// </summary>
    public long WorkingBytes { get; private init; }

    /// <summary>条带 / 分块偏移数组。</summary>
    private TiffField SegmentOffsets { get; init; }

    /// <summary>条带 / 分块字节数数组；null 表示缺失、按 <see cref="SegmentBytes"/> 计算（只允许不压缩的单条带图）。</summary>
    private TiffField? SegmentByteCounts { get; init; }

    /// <summary>
    /// 读第一个 IFD 并校验成一份布局。不分配与图像尺寸成正比的任何东西。
    /// </summary>
    /// <param name="data">整份文件。</param>
    /// <exception cref="UnknownImageFormatException">不支持的变体。</exception>
    /// <exception cref="InvalidImageContentException">标签缺失、越界或自相矛盾。</exception>
    public static TiffImageLayout Read(ReadOnlySpan<byte> data)
    {
        var header = TiffHeader.Read(data);
        var directory = TiffDirectory.Read(data, header);

        var width = ReadDimension(directory, TiffTag.ImageWidth, "ImageWidth");
        var height = ReadDimension(directory, TiffTag.ImageLength, "ImageLength");
        var compression = ReadCompression(directory);

        var samplesPerPixel = directory.GetScalar(TiffTag.SamplesPerPixel, 1);
        if (samplesPerPixel == 0)
        {
            throw new InvalidImageContentException("The TIFF image declares zero samples per pixel.");
        }

        if (samplesPerPixel > MaxSamplesPerPixel)
        {
            throw new UnknownImageFormatException($"TIFF images with {samplesPerPixel} samples per pixel are not supported.");
        }

        var spp = (int)samplesPerPixel;
        var bitsPerSample = ReadBitsPerSample(directory, spp);
        EnsureUnsignedSamples(directory, spp);

        var photometric = ReadPhotometric(directory, compression, spp);
        var colorSamples = ColorSampleCount(photometric);
        if (spp < colorSamples)
        {
            throw new InvalidImageContentException($"The TIFF image has {spp} samples per pixel but its color model needs {colorSamples}.");
        }

        EnsureSupportedDepth(photometric, compression, bitsPerSample, spp);

        var alpha = ReadAlpha(directory, spp - colorSamples);
        var planar = directory.GetScalar(TiffTag.PlanarConfiguration, PlanarContiguous);
        if (planar is not (PlanarContiguous or PlanarSeparate))
        {
            throw new InvalidImageContentException($"TIFF PlanarConfiguration {planar} is not defined.");
        }

        var fillOrder = directory.GetScalar(TiffTag.FillOrder, 1);
        if (fillOrder is not (1 or FillOrderLsbFirst))
        {
            throw new InvalidImageContentException($"TIFF FillOrder {fillOrder} is not defined.");
        }

        var predictor = ReadPredictor(directory, compression, bitsPerSample);
        var t4TwoDimensional = ReadCcittOptions(directory, compression);
        TiffField? colorMap = photometric == TiffPhotometric.Palette ? ReadColorMap(directory, bitsPerSample) : null;

        var planes = planar == PlanarSeparate && spp > 1 ? spp : 1;
        var bitsPerBufferPixel = bitsPerSample * (planes == 1 ? spp : 1);
        var orientation = directory.GetScalar(TiffTag.Orientation, OrientationTransform.Normal);

        var isTiled = directory.Contains(TiffTag.TileWidth) || directory.Contains(TiffTag.TileLength);
        var segment = isTiled
            ? ReadTileGeometry(directory, width, height)
            : ReadStripGeometry(directory, width, height);

        // 行字节数最多约 2^35：超过数组上限时整段大小记为 long.MaxValue（饱和），乘积不会溢出 64 位。
        var rowBytes = (((long)segment.Width * bitsPerBufferPixel) + 7) / 8;
        var segmentBytes = rowBytes > Array.MaxLength ? long.MaxValue : rowBytes * segment.Height;

        // 条带 / 分块总数（各平面合计）与每个平面的像素数挂钩，固定的下限也按合计算（见 MinSegmentAllowance）。
        // 个数与像素数都可达 2^62，再乘平面数会溢出 64 位：个数用 128 位算，像素数先除后乘。
        var segmentCount = (Int128)segment.Across * segment.Down * planes;
        if (segmentCount > Math.Max(MinSegmentAllowance, (long)width * height / MinPixelsPerSegment * planes))
        {
            throw new UnknownImageFormatException(
                $"The TIFF image is split into {segmentCount} {(isTiled ? "tiles" : "strips")}, too many for a {width}x{height} image with {planes} plane(s).");
        }

        var (offsets, byteCounts) = ReadSegmentArrays(directory, isTiled, (long)segmentCount, compression);
        var workingBytes = WorkingMemory(segmentBytes, planes, segment.Width, spp, IsCcitt(compression));

        return new TiffImageLayout
        {
            Width = width,
            Height = height,
            Orientation = orientation is >= 1 and <= 8 ? (int)orientation : OrientationTransform.Normal,
            ByteOrder = directory.ByteOrder,
            BitsPerSample = bitsPerSample,
            SamplesPerPixel = spp,
            ColorSamples = colorSamples,
            Alpha = alpha,
            Photometric = photometric,
            Compression = compression,
            HorizontalPredictor = predictor,
            ReverseBitOrder = fillOrder == FillOrderLsbFirst,
            T4TwoDimensional = t4TwoDimensional,
            ColorMap = colorMap,
            IsTiled = isTiled,
            SegmentWidth = segment.Width,
            SegmentHeight = segment.Height,
            SegmentsAcross = segment.Across,
            SegmentsDown = segment.Down,
            Planes = planes,
            BitsPerBufferPixel = bitsPerBufferPixel,
            SegmentRowBytes = rowBytes,
            SegmentBytes = segmentBytes,
            WorkingBytes = workingBytes,
            SegmentOffsets = offsets,
            SegmentByteCounts = byteCounts
        };
    }

    /// <summary>
    /// 解码要分配的工作内存在预算之内，且一个条带 / 分块的解压缓冲区放得进一个数组；
    /// 之后 <see cref="SegmentRowBytes"/> 与 <see cref="SegmentBytes"/> 都可以当 int 用。
    /// </summary>
    /// <remarks>
    /// 预算 = max(<see cref="MinWorkingMemoryBudget"/>, <see cref="WorkingMemoryPerOutputByte"/> × 输出像素缓冲区)，
    /// 由图像<b>实际要输出</b>的大小决定，而不是由文件声明的分块尺寸、样本数与位深决定。
    /// 在像素上限检查之后调用，这样「声明巨大尺寸」先由上限拒绝。
    /// </remarks>
    /// <exception cref="UnknownImageFormatException">条带 / 分块的工作内存与图像尺寸不相称。</exception>
    public void EnsureWorkingMemoryWithinBudget()
    {
        var budget = Math.Max(MinWorkingMemoryBudget, (long)Width * Height * OutputBytesPerPixel * WorkingMemoryPerOutputByte);
        if (SegmentBytes > Array.MaxLength || WorkingBytes > budget)
        {
            throw new UnknownImageFormatException(
                $"Decoding the strips or tiles of this {Width}x{Height} TIFF image needs {WorkingBytes} bytes of working memory, more than its size justifies ({budget}).");
        }
    }

    /// <summary>
    /// 第 <paramref name="index"/> 个条带 / 分块的压缩数据在文件里的范围（平面 p 的第 s 个是 p × <see cref="SegmentsPerPlane"/> + s）。
    /// </summary>
    /// <exception cref="InvalidImageContentException">范围超出文件。</exception>
    public (int Offset, int Length) GetSegmentRange(ReadOnlySpan<byte> data, int index)
    {
        long offset = SegmentOffsets.ReadUInt(data, ByteOrder, index);
        long length = SegmentByteCounts is { } counts ? counts.ReadUInt(data, ByteOrder, index) : SegmentBytes;

        // 偏移与长度都来自文件（缺失的字节数按几何算出，可能饱和成 long.MaxValue）：
        // 先比偏移，再拿长度与剩余字节比，不做可能溢出的加法。
        if (offset > data.Length || length > data.Length - offset)
        {
            throw new InvalidImageContentException(
                $"TIFF {(IsTiled ? "tile" : "strip")} {index} ({length} bytes at offset {offset}) extends past the end of the file.");
        }

        return ((int)offset, (int)length);
    }

    /// <summary>ImageWidth / ImageLength：必须有，至少 1，放得进 int。</summary>
    private static int ReadDimension(TiffDirectory directory, ushort tag, string name)
    {
        if (!directory.Contains(tag))
        {
            throw new InvalidImageContentException($"The TIFF image has no {name}.");
        }

        var value = directory.GetScalar(tag, 0);
        if (value == 0 || value > int.MaxValue)
        {
            throw new InvalidImageContentException($"The TIFF image declares {name} {value}.");
        }

        return (int)value;
    }

    /// <summary>Compression：认得的取值之外一律不支持。</summary>
    private static TiffCompression ReadCompression(TiffDirectory directory)
    {
        var value = directory.GetScalar(TiffTag.Compression, (uint)TiffCompression.None);
        return value switch
        {
            (uint)TiffCompression.None => TiffCompression.None,
            (uint)TiffCompression.CcittRle => TiffCompression.CcittRle,
            (uint)TiffCompression.CcittT4 => TiffCompression.CcittT4,
            (uint)TiffCompression.CcittT6 => TiffCompression.CcittT6,
            (uint)TiffCompression.Lzw => TiffCompression.Lzw,
            (uint)TiffCompression.Deflate or (uint)TiffCompression.DeflateLegacy => TiffCompression.Deflate,
            (uint)TiffCompression.PackBits => TiffCompression.PackBits,
            (uint)TiffCompression.OldJpeg or (uint)TiffCompression.Jpeg => throw new UnknownImageFormatException("JPEG-compressed TIFF is not supported."),
            _ => throw new UnknownImageFormatException($"TIFF compression {value} is not supported.")
        };
    }

    /// <summary>
    /// BitsPerSample：每个样本一个值且全部相同；只有一个值时视为所有样本共用（有写入器这样写）。
    /// 只读前 SamplesPerPixel 个值，多出来的不看。
    /// </summary>
    private static int ReadBitsPerSample(TiffDirectory directory, int samplesPerPixel)
    {
        if (directory.Find(TiffTag.BitsPerSample) is not { } field)
        {
            return 1;
        }

        var first = directory.ReadValue(field, 0);
        var count = Math.Min(field.Count, samplesPerPixel);
        for (var i = 1; i < count; i++)
        {
            if (directory.ReadValue(field, i) != first)
            {
                throw new UnknownImageFormatException("TIFF images whose samples have different bit depths are not supported.");
            }
        }

        if (first is not (1 or 2 or 4 or 8 or 16))
        {
            throw new UnknownImageFormatException($"TIFF images with {first} bits per sample are not supported.");
        }

        return (int)first;
    }

    /// <summary>SampleFormat：只支持无符号整数（与未定义）；有符号整数、浮点、复数一律不支持。</summary>
    private static void EnsureUnsignedSamples(TiffDirectory directory, int samplesPerPixel)
    {
        if (directory.Find(TiffTag.SampleFormat) is not { } field)
        {
            return;
        }

        var count = Math.Min(field.Count, samplesPerPixel);
        for (var i = 0; i < count; i++)
        {
            var format = directory.ReadValue(field, i);
            if (format is not (SampleFormatUnsigned or SampleFormatVoid))
            {
                throw new UnknownImageFormatException($"TIFF sample format {format} (signed or floating-point samples) is not supported.");
            }
        }
    }

    /// <summary>
    /// PhotometricInterpretation。缺失时按 libtiff 的思路推断：CCITT 压缩是白为 0（传真的约定），
    /// 三个及以上样本是 RGB，否则是黑为 0 的灰度。
    /// </summary>
    private static TiffPhotometric ReadPhotometric(TiffDirectory directory, TiffCompression compression, int samplesPerPixel)
    {
        if (!directory.Contains(TiffTag.Photometric))
        {
            if (IsCcitt(compression))
            {
                return TiffPhotometric.WhiteIsZero;
            }

            return samplesPerPixel >= 3 ? TiffPhotometric.Rgb : TiffPhotometric.BlackIsZero;
        }

        var value = directory.GetScalar(TiffTag.Photometric, 0);
        return value switch
        {
            (uint)TiffPhotometric.WhiteIsZero => TiffPhotometric.WhiteIsZero,
            (uint)TiffPhotometric.BlackIsZero => TiffPhotometric.BlackIsZero,
            (uint)TiffPhotometric.Rgb => TiffPhotometric.Rgb,
            (uint)TiffPhotometric.Palette => TiffPhotometric.Palette,
            (uint)TiffPhotometric.Separated => ReadInkSet(directory),
            _ => throw new UnknownImageFormatException($"TIFF photometric interpretation {value} is not supported.")
        };
    }

    /// <summary>分色图只支持 InkSet = 1（CMYK）。</summary>
    private static TiffPhotometric ReadInkSet(TiffDirectory directory)
    {
        var inkSet = directory.GetScalar(TiffTag.InkSet, InkSetCmyk);
        if (inkSet != InkSetCmyk)
        {
            throw new UnknownImageFormatException($"TIFF separated images with InkSet {inkSet} are not supported; only CMYK is.");
        }

        return TiffPhotometric.Separated;
    }

    private static int ColorSampleCount(TiffPhotometric photometric) => photometric switch
    {
        TiffPhotometric.Rgb => 3,
        TiffPhotometric.Separated => 4,
        _ => 1
    };

    /// <summary>颜色模型、压缩方式与位深的组合是否支持。</summary>
    private static void EnsureSupportedDepth(TiffPhotometric photometric, TiffCompression compression, int bitsPerSample, int samplesPerPixel)
    {
        if (photometric == TiffPhotometric.Palette && bitsPerSample > 8)
        {
            throw new UnknownImageFormatException("TIFF palette images with more than 8 bits per sample are not supported.");
        }

        if (photometric == TiffPhotometric.Separated && bitsPerSample != 8)
        {
            throw new UnknownImageFormatException("Only 8-bit CMYK TIFF images are supported.");
        }

        // 传真编码只描述黑白两色、一个样本：别的组合不是合法的 CCITT 数据，解码器也无从解释。
        if (IsCcitt(compression)
            && (bitsPerSample != 1 || samplesPerPixel != 1 || photometric is not (TiffPhotometric.WhiteIsZero or TiffPhotometric.BlackIsZero)))
        {
            throw new UnknownImageFormatException("CCITT-compressed TIFF images must be bilevel (1 bit per pixel, one sample, black-and-white).");
        }
    }

    /// <summary>
    /// ExtraSamples：额外样本里只有第一个的 alpha 含义被使用；未指定的额外样本忽略。
    /// 标签声明的额外样本比实际多是自相矛盾。
    /// </summary>
    private static TiffAlphaKind ReadAlpha(TiffDirectory directory, int extraSamples)
    {
        if (directory.Find(TiffTag.ExtraSamples) is not { } field)
        {
            return TiffAlphaKind.None;
        }

        if (field.Count > extraSamples)
        {
            throw new InvalidImageContentException($"The TIFF image declares {field.Count} extra samples but only has room for {extraSamples}.");
        }

        return directory.ReadValue(field, 0) switch
        {
            ExtraSampleAssociated => TiffAlphaKind.Associated,
            ExtraSampleUnassociated => TiffAlphaKind.Unassociated,
            _ => TiffAlphaKind.None
        };
    }

    /// <summary>
    /// Predictor：1 无，2 水平差分（只对 8 / 16 位样本定义），3 浮点不支持。
    /// libtiff 只在 LZW 与 Deflate 上执行预测器，其它压缩方式上的 Predictor 标签被忽略，这里一样。
    /// </summary>
    private static bool ReadPredictor(TiffDirectory directory, TiffCompression compression, int bitsPerSample)
    {
        var predictor = directory.GetScalar(TiffTag.Predictor, 1);
        if (compression is not (TiffCompression.Lzw or TiffCompression.Deflate) || predictor == 1)
        {
            return false;
        }

        if (predictor == PredictorFloatingPoint)
        {
            throw new UnknownImageFormatException("The TIFF floating-point predictor is not supported.");
        }

        if (predictor != PredictorHorizontal)
        {
            throw new UnknownImageFormatException($"TIFF predictor {predictor} is not supported.");
        }

        if (bitsPerSample is not (8 or 16))
        {
            throw new UnknownImageFormatException($"The TIFF horizontal predictor is not supported with {bitsPerSample}-bit samples.");
        }

        return true;
    }

    /// <summary>T4Options / T6Options：非压缩模式不支持；返回 T.4 是否允许二维编码。</summary>
    private static bool ReadCcittOptions(TiffDirectory directory, TiffCompression compression)
    {
        if (compression == TiffCompression.CcittT4)
        {
            var options = directory.GetScalar(TiffTag.T4Options, 0);
            if ((options & CcittUncompressedBit) != 0)
            {
                throw new UnknownImageFormatException("CCITT T.4 uncompressed mode is not supported.");
            }

            return (options & T4TwoDimensionalBit) != 0;
        }

        if (compression == TiffCompression.CcittT6 && (directory.GetScalar(TiffTag.T6Options, 0) & CcittUncompressedBit) != 0)
        {
            throw new UnknownImageFormatException("CCITT T.6 uncompressed mode is not supported.");
        }

        return false;
    }

    /// <summary>ColorMap：调色板图必须有，且至少 3 × 2^位深 个值；多出来的不读。</summary>
    private static TiffField ReadColorMap(TiffDirectory directory, int bitsPerSample)
    {
        var required = 3 << bitsPerSample;
        if (directory.Find(TiffTag.ColorMap) is not { } field)
        {
            throw new InvalidImageContentException("The TIFF palette image has no ColorMap.");
        }

        if (field.Count < required)
        {
            throw new InvalidImageContentException($"The TIFF ColorMap has {field.Count} values; {bitsPerSample}-bit palette images need {required}.");
        }

        return field;
    }

    /// <summary>条带几何：RowsPerStrip 缺省是整幅图；0 也按整幅图处理；大于高度时截到高度。</summary>
    private static (int Width, int Height, int Across, int Down) ReadStripGeometry(TiffDirectory directory, int width, int height)
    {
        var rowsPerStrip = directory.GetScalar(TiffTag.RowsPerStrip, DefaultRowsPerStrip);
        var rows = rowsPerStrip == 0 || rowsPerStrip > height ? height : (int)rowsPerStrip;
        var down = (int)(((long)height + rows - 1) / rows);
        return (width, rows, 1, down);
    }

    /// <summary>
    /// 分块几何：TileWidth 与 TileLength 都必须有且为正；网格面积不能远超图像面积（见 <see cref="MaxTileGridPadding"/>）。
    /// </summary>
    private static (int Width, int Height, int Across, int Down) ReadTileGeometry(TiffDirectory directory, int width, int height)
    {
        if (!directory.Contains(TiffTag.TileWidth) || !directory.Contains(TiffTag.TileLength))
        {
            throw new InvalidImageContentException("The tiled TIFF image needs both TileWidth and TileLength.");
        }

        var tileWidth = directory.GetScalar(TiffTag.TileWidth, 0);
        var tileLength = directory.GetScalar(TiffTag.TileLength, 0);
        if (tileWidth == 0 || tileLength == 0 || tileWidth > int.MaxValue || tileLength > int.MaxValue)
        {
            throw new InvalidImageContentException($"The TIFF image declares a tile size of {tileWidth}x{tileLength}.");
        }

        var across = ((long)width + tileWidth - 1) / tileWidth;
        var down = ((long)height + tileLength - 1) / tileLength;

        // 网格的宽与高各自最多约 2^33，乘积用 128 位算。上限挡住的是「小图 + 巨大分块」：
        // 那样的文件只需几十个字节，却要求按分块尺寸分配缓冲区并解压整块的像素。
        var gridArea = (Int128)(across * tileWidth) * (down * tileLength);
        var allowance = Int128.Max((Int128)width * height * MaxTileGridPadding, MinTileGridAllowance);
        if (gridArea > allowance)
        {
            throw new InvalidImageContentException($"The TIFF tile size {tileWidth}x{tileLength} is out of proportion to the {width}x{height} image.");
        }

        return ((int)tileWidth, (int)tileLength, (int)across, (int)down);
    }

    /// <summary>
    /// 偏移与字节数数组：至少要有几何要求的项数。StripByteCounts 缺失只在「不压缩、只有一个条带」时接受，
    /// 那时字节数可以从几何算出；读取范围时同样要落在文件之内。
    /// </summary>
    private static (TiffField Offsets, TiffField? ByteCounts) ReadSegmentArrays(TiffDirectory directory, bool isTiled, long segmentCount, TiffCompression compression)
    {
        var offsetsTag = isTiled ? TiffTag.TileOffsets : TiffTag.StripOffsets;
        var countsTag = isTiled ? TiffTag.TileByteCounts : TiffTag.StripByteCounts;
        var kind = isTiled ? "tile" : "strip";

        if (directory.Find(offsetsTag) is not { } offsets)
        {
            throw new InvalidImageContentException($"The TIFF image has no {kind} offsets.");
        }

        if (offsets.Count < segmentCount)
        {
            throw new InvalidImageContentException($"The TIFF image needs {segmentCount} {kind} offsets but declares {offsets.Count}.");
        }

        if (directory.Find(countsTag) is { } counts)
        {
            if (counts.Count < segmentCount)
            {
                throw new InvalidImageContentException($"The TIFF image needs {segmentCount} {kind} byte counts but declares {counts.Count}.");
            }

            return (offsets, counts);
        }

        if (isTiled || segmentCount != 1 || compression != TiffCompression.None)
        {
            throw new InvalidImageContentException($"The TIFF image has no {kind} byte counts.");
        }

        return (offsets, null);
    }

    /// <summary>工作内存的估算，见 <see cref="WorkingBytes"/>；各项都已被几何限制在 2^35 左右，相加不会溢出。</summary>
    private static long WorkingMemory(long segmentBytes, int planes, int segmentWidth, int samplesPerPixel, bool ccitt)
    {
        if (segmentBytes > Array.MaxLength)
        {
            return long.MaxValue;
        }

        var samplesRow = (long)segmentWidth * samplesPerPixel * sizeof(ushort);
        var changes = ccitt ? ((long)segmentWidth + 3) * CcittBytesPerColumn : 0;
        return (segmentBytes * planes) + samplesRow + changes;
    }

    private static bool IsCcitt(TiffCompression compression) =>
        compression is TiffCompression.CcittRle or TiffCompression.CcittT4 or TiffCompression.CcittT6;
}
