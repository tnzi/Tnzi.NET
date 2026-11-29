namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 编码端的一个记号：一个字面量像素，或一次 LZ77 复制。
/// </summary>
/// <param name="Length">复制的像素数；0 表示字面量。</param>
/// <param name="DistanceCode">复制的距离码（已经换算成 RFC 9649 第 3.6.2.2.1 节的距离码）；字面量为 0。</param>
internal readonly record struct Vp8LToken(int Length, int DistanceCode)
{
    /// <summary>字面量记号。</summary>
    public static Vp8LToken Literal => default;

    /// <summary>是否是复制。</summary>
    public bool IsCopy => Length > 0;
}
