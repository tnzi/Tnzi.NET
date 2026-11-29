namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// VP8 帧开头 10 字节的未压缩部分：帧标记（3 字节）、关键帧起始码（3 字节）与宽高（各 2 字节）。
/// </summary>
/// <param name="Version">版本（profile），0-3。规范里它选择运动补偿的插值方式与建议的环路滤波类型；关键帧没有运动补偿，
/// 环路滤波类型以帧头的 filter_type 位为准，所以四个版本走同一条解码路径（与 libwebp 一致）。</param>
/// <param name="FirstPartitionSize">第一分区（帧头 + 全部宏块模式）的字节数，已确认不超出数据。</param>
/// <param name="Width">帧宽（14 位，已去掉缩放位），1-16383。</param>
/// <param name="Height">帧高（14 位，已去掉缩放位），1-16383。</param>
/// <remarks>RFC 6386 第 9.1 节与第 19.1 节。</remarks>
internal readonly record struct Vp8FrameTag(int Version, int FirstPartitionSize, int Width, int Height)
{
    /// <summary>未压缩部分的长度：帧标记 3 字节 + 起始码 3 字节 + 宽高 4 字节。</summary>
    public const int Size = 10;

    /// <summary>规范定义过的最大版本号（RFC 6386 第 9.1 节：0-3）。</summary>
    private const int MaxVersion = 3;

    /// <summary>宽高字段里真正表示尺寸的低 14 位；高 2 位是缩放提示，解码不用。</summary>
    private const int DimensionMask = 0x3FFF;

    /// <summary>
    /// 解析并校验帧的未压缩部分。
    /// </summary>
    /// <param name="payload">WebP「VP8 」块的内容，从帧标记开始。</param>
    /// <exception cref="InvalidImageContentException">数据太短、不是关键帧、版本未定义、不显示、起始码不对、第一分区越界或尺寸为 0。</exception>
    public static Vp8FrameTag Read(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < Size)
        {
            throw new InvalidImageContentException($"The VP8 frame header needs {Size} bytes but only {payload.Length} are present.");
        }

        var tag = payload[0] | (payload[1] << 8) | (payload[2] << 16);

        // WebP 只装一帧静止画面，帧间帧（依赖前一帧）在这里没有参考帧可用，只能是损坏的数据
        if ((tag & 1) != 0)
        {
            throw new InvalidImageContentException("The VP8 frame is an inter frame; a WebP image holds a single key frame.");
        }

        var version = (tag >> 1) & 7;
        if (version > MaxVersion)
        {
            throw new InvalidImageContentException($"The VP8 frame declares the undefined version {version}.");
        }

        if (((tag >> 4) & 1) == 0)
        {
            throw new InvalidImageContentException("The VP8 frame is marked as not shown.");
        }

        // 第一分区的长度是 19 位、由文件声明的数：先确认它落在数据之内，之后才拿它切分区
        var firstPartitionSize = tag >> 5;
        if (firstPartitionSize > payload.Length - Size)
        {
            throw new InvalidImageContentException(
                $"The VP8 first partition declares {firstPartitionSize} bytes but only {payload.Length - Size} follow the frame header.");
        }

        if (payload[3] != 0x9D || payload[4] != 0x01 || payload[5] != 0x2A)
        {
            throw new InvalidImageContentException("The VP8 key frame start code is missing.");
        }

        var width = (payload[6] | (payload[7] << 8)) & DimensionMask;
        var height = (payload[8] | (payload[9] << 8)) & DimensionMask;
        if (width == 0 || height == 0)
        {
            throw new InvalidImageContentException($"The VP8 frame declares a size of {width}x{height}.");
        }

        return new Vp8FrameTag(version, firstPartitionSize, width, height);
    }
}
