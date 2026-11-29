namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 一个已经过边界校验的块：类型与数据（数据是输入的一段切片，不复制）。
/// </summary>
/// <remarks>
/// 关键块的 CRC 已由 <see cref="PngChunkReader"/> 校验；辅助块的 CRC 只在解码器要用它的内容时
/// 才按 <see cref="CrcMatches"/> 检查（eXIf、fcTL、fdAT），用不到的辅助块不必为它花这份计算。
/// </remarks>
internal readonly ref struct PngChunk
{
    /// <summary>
    /// 初始化一个块。
    /// </summary>
    /// <param name="type">块类型（四个字节按大端读成的整数）。</param>
    /// <param name="data">块数据。</param>
    /// <param name="storedCrc">文件里记录的 CRC。</param>
    public PngChunk(uint type, ReadOnlySpan<byte> data, uint storedCrc)
    {
        Type = type;
        Data = data;
        StoredCrc = storedCrc;
    }

    /// <summary>块类型，见 <see cref="PngChunkType"/>。</summary>
    public uint Type { get; }

    /// <summary>块数据。</summary>
    public ReadOnlySpan<byte> Data { get; }

    /// <summary>文件里记录的 CRC。</summary>
    public uint StoredCrc { get; }

    /// <summary>记录的 CRC 是否与类型加数据算出来的一致。</summary>
    public bool CrcMatches()
    {
        Span<byte> type = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(type, Type);
        return Crc32.Compute(type, Data) == StoredCrc;
    }
}
