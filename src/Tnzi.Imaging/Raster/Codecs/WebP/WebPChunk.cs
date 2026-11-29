namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一个 RIFF 块：FourCC 与内容在整份文件里的位置。
/// </summary>
/// <param name="FourCC">块类型。</param>
/// <param name="Offset">内容（块头之后）在文件里的偏移。</param>
/// <param name="Length">内容长度（不含补齐字节）；已经校验过不越过所在区域的末尾。</param>
internal readonly record struct WebPChunk(uint FourCC, int Offset, int Length)
{
    /// <summary>从整份文件里取出这个块的内容。</summary>
    public ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> data) => data.Slice(Offset, Length);
}
