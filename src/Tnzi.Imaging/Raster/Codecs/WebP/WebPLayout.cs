namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 解析容器得到的结构：画布尺寸（扩展格式）、是否动画，以及要解码的第一帧。
/// </summary>
/// <param name="IsExtended">是否有 <c>VP8X</c> 头。</param>
/// <param name="IsAnimated">VP8X 的动画标志。</param>
/// <param name="CanvasWidth">VP8X 声明的画布宽度（简单格式为 0）。</param>
/// <param name="CanvasHeight">VP8X 声明的画布高度（简单格式为 0）。</param>
/// <param name="Frame">第一帧。</param>
internal sealed record WebPLayout(bool IsExtended, bool IsAnimated, int CanvasWidth, int CanvasHeight, WebPFrame Frame);
