namespace Tnzi.Imaging.Raster.Text;

/// <summary>
/// 字形轮廓上的一个点（字体单位，y 向上）。
/// </summary>
/// <param name="X">x 坐标。</param>
/// <param name="Y">y 坐标。</param>
/// <param name="OnCurve">在曲线上（端点）还是曲线外（二次贝塞尔的控制点）。</param>
internal readonly record struct GlyphPoint(float X, float Y, bool OnCurve);
