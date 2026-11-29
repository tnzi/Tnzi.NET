namespace Tnzi.Imaging.Raster;

/// <summary>
/// 纯色画刷。
/// </summary>
[ExperimentalApi(Reason = "Vector drawing covers what the framework draws today (paths, solid and linear brushes); its surface may still change")]
public sealed class SolidBrush : Brush
{
    /// <summary>
    /// 新建一个纯色画刷。
    /// </summary>
    /// <param name="color">颜色（可带 alpha）。</param>
    public SolidBrush(Rgba32 color)
    {
        Color = color;
    }

    /// <summary>颜色。</summary>
    public Rgba32 Color { get; }

    internal override void GetColors(int x, int y, Span<Rgba32> colors) => colors.Fill(Color);
}
