namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 要解码的那一帧：码流块、可选的 alpha 块，以及（动画时）它在画布上的矩形。
/// </summary>
/// <param name="Bitstream"><c>VP8 </c> 或 <c>VP8L</c> 块。</param>
/// <param name="Alpha"><c>ALPH</c> 块（只对 <c>VP8 </c> 码流有意义）。</param>
/// <param name="X">帧在画布上的左边（动画帧；静态图为 0）。</param>
/// <param name="Y">帧在画布上的上边（动画帧；静态图为 0）。</param>
/// <param name="Width">ANMF 声明的帧宽（动画帧；静态图为 0，尺寸以码流为准）。</param>
/// <param name="Height">ANMF 声明的帧高（动画帧；静态图为 0）。</param>
internal sealed record WebPFrame(WebPChunk Bitstream, WebPChunk? Alpha, int X, int Y, int Width, int Height);
