namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 文件头声明的字节序（<c>II</c> 小端，<c>MM</c> 大端），IFD 里的整数与 16 位样本都按它读。
/// </summary>
/// <param name="BigEndian">是否大端（<c>MM</c>）。</param>
internal readonly record struct TiffByteOrder(bool BigEndian)
{
    /// <summary>读一个 16 位无符号整数（调用方保证 <paramref name="offset"/> 起有两个字节）。</summary>
    public ushort UInt16(ReadOnlySpan<byte> data, int offset) =>
        BigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2))
            : BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));

    /// <summary>读一个 32 位无符号整数（调用方保证 <paramref name="offset"/> 起有四个字节）。</summary>
    public uint UInt32(ReadOnlySpan<byte> data, int offset) =>
        BigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4))
            : BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
}
