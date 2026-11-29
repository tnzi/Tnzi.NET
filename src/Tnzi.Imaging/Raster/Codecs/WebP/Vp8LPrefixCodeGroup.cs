namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一组前缀码（RFC 9649 第 3.7.2 节的 prefix code group）：绿色 / 回溯长度 / 颜色缓存共用第一个，
/// 红、蓝、alpha 各一个，回溯距离一个。
/// </summary>
/// <param name="Green">码 #1：绿色（0..255）、回溯长度前缀（256..279）、颜色缓存下标（280 起）。</param>
/// <param name="Red">码 #2：红色。</param>
/// <param name="Blue">码 #3：蓝色。</param>
/// <param name="Alpha">码 #4：alpha。</param>
/// <param name="Distance">码 #5：回溯距离前缀（0..39）。</param>
internal sealed record Vp8LPrefixCodeGroup(
    Vp8LPrefixCode Green,
    Vp8LPrefixCode Red,
    Vp8LPrefixCode Blue,
    Vp8LPrefixCode Alpha,
    Vp8LPrefixCode Distance)
{
    /// <summary>五个码的解码表项总数（计入码表预算）。</summary>
    public long TableSize => (long)Green.TableSize + Red.TableSize + Blue.TableSize + Alpha.TableSize + Distance.TableSize;
}
