namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// TIFF 文件头（TIFF 6.0 第 2 节）：字节序标记、魔数 42、第一个 IFD 的偏移。
/// </summary>
/// <param name="ByteOrder">字节序。</param>
/// <param name="FirstIfdOffset">第一个 IFD 的偏移，已确认落在文件之内。</param>
internal readonly record struct TiffHeader(TiffByteOrder ByteOrder, int FirstIfdOffset)
{
    /// <summary>经典 TIFF 文件头的长度：字节序 2 + 魔数 2 + IFD 偏移 4。</summary>
    public const int Length = 8;

    /// <summary>经典 TIFF 的魔数。</summary>
    private const ushort ClassicMagic = 42;

    /// <summary>BigTIFF 的魔数（64 位偏移与条目数）。</summary>
    private const ushort BigTiffMagic = 43;

    /// <summary>小端标记 <c>II</c>。</summary>
    private const byte LittleEndianMark = (byte)'I';

    /// <summary>大端标记 <c>MM</c>。</summary>
    private const byte BigEndianMark = (byte)'M';

    /// <summary>
    /// 开头四个字节是不是 TIFF（经典或 BigTIFF）。
    /// </summary>
    /// <remarks>
    /// BigTIFF 也算匹配：这样解码时能告诉用户「这是 BigTIFF，请另存为经典 TIFF」，
    /// 而不是一句「认不出的格式」。
    /// </remarks>
    public static bool IsMatch(ReadOnlySpan<byte> header)
    {
        if (header.Length < 4)
        {
            return false;
        }

        var magic = ReadMagic(header);
        return magic is ClassicMagic or BigTiffMagic;
    }

    /// <summary>
    /// 读文件头。
    /// </summary>
    /// <exception cref="UnknownImageFormatException">不是 TIFF，或者是 BigTIFF。</exception>
    /// <exception cref="InvalidImageContentException">第一个 IFD 的偏移落在文件之外。</exception>
    public static TiffHeader Read(ReadOnlySpan<byte> data)
    {
        if (!IsMatch(data))
        {
            throw new UnknownImageFormatException("The data is not a TIFF image.");
        }

        var order = new TiffByteOrder(data[0] == BigEndianMark);

        // BigTIFF 的 IFD 条目数是 64 位的：ImageSharp 3.1 就是在这里对一个 24 字节的文件声明的
        // 50 亿个条目逐个空转（GHSA-wmxv-xphr-5c9g）。本解码器不读 BigTIFF，按魔数直接拒绝，一个条目也不碰。
        if (ReadMagic(data) == BigTiffMagic)
        {
            throw new UnknownImageFormatException("BigTIFF is not supported. Save the image as a classic TIFF, PNG or JPEG.");
        }

        if (data.Length < Length)
        {
            throw new InvalidImageContentException("The TIFF header is truncated.");
        }

        var offset = order.UInt32(data, 4);
        if (offset < Length || offset > data.Length - 2)
        {
            throw new InvalidImageContentException($"The first TIFF directory offset {offset} is outside the file.");
        }

        return new TiffHeader(order, (int)offset);
    }

    /// <summary>按开头的字节序标记读魔数；字节序标记无效时返回 0。</summary>
    private static ushort ReadMagic(ReadOnlySpan<byte> header)
    {
        if (header[0] == LittleEndianMark && header[1] == LittleEndianMark)
        {
            return BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(2, 2));
        }

        if (header[0] == BigEndianMark && header[1] == BigEndianMark)
        {
            return BinaryPrimitives.ReadUInt16BigEndian(header.Slice(2, 2));
        }

        return 0;
    }
}
