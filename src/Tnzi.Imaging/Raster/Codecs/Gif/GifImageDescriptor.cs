namespace Tnzi.Imaging.Raster.Codecs.Gif;

/// <summary>
/// 第一幅图像的描述（GIF89a 规范第 20 节 Image Descriptor）及解码它所需的一切：颜色表、透明索引、LZW 数据的位置。
/// </summary>
/// <param name="Left">帧在逻辑屏幕上的左边距。</param>
/// <param name="Top">帧在逻辑屏幕上的上边距。</param>
/// <param name="Width">帧宽（可以是 0）。</param>
/// <param name="Height">帧高（可以是 0）。</param>
/// <param name="Interlaced">是否隔行（第 20 节与附录 E 的四遍顺序）。</param>
/// <param name="ColorTableOffset">生效的颜色表（局部表优先，否则全局表）在文件里的偏移；没有颜色表时为 -1。</param>
/// <param name="ColorTableEntries">颜色表的项数（2 到 256）；没有颜色表时为 0。</param>
/// <param name="TransparentIndex">图形控制扩展给出的透明索引；没有时为 -1。</param>
/// <param name="MinimumCodeSize">LZW 最小码长（2-8）。</param>
/// <param name="DataOffset">LZW 数据子块链的起点。</param>
internal readonly record struct GifImageDescriptor(
    int Left,
    int Top,
    int Width,
    int Height,
    bool Interlaced,
    int ColorTableOffset,
    int ColorTableEntries,
    int TransparentIndex,
    int MinimumCodeSize,
    int DataOffset);
