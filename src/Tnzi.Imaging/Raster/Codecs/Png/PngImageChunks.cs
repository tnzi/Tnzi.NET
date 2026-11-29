namespace Tnzi.Imaging.Raster.Codecs.Png;

/// <summary>
/// 走完块序列之后解码要用到的东西：调色板、透明度、要解的那一帧的位置，以及它的 zlib 数据。
/// </summary>
/// <remarks>调色板与透明度是输入的切片，不复制；zlib 数据拼接在一块内存里，总长不超过输入本身。</remarks>
internal readonly ref struct PngImageChunks
{
    /// <summary>PLTE 数据（索引图已按位深截断；非索引图为空）。</summary>
    public ReadOnlySpan<byte> Palette { get; init; }

    /// <summary>tRNS 数据；没有或被忽略时为空。</summary>
    public ReadOnlySpan<byte> Transparency { get; init; }

    /// <summary>要解的那一帧在画布上的位置与尺寸。</summary>
    public PngFrameRegion Region { get; init; }

    /// <summary>那一帧的 zlib 数据（IDAT 或第一个动画帧的 fdAT 拼接），位置在开头。</summary>
    public required MemoryStream ImageData { get; init; }
}
