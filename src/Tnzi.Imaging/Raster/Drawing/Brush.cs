namespace Tnzi.Imaging.Raster;

/// <summary>
/// 填充用的画刷：决定形状内每个像素的颜色。
/// </summary>
/// <remarks>
/// 只有 <see cref="SolidBrush"/> 与 <see cref="LinearGradientBrush"/> 两种，不能在包外派生：
/// 画刷按行批量出色，那个接口是光栅化器的内部细节，不值得作为公开的扩展点固定下来。
/// 画刷不可变，可以在多次绘制、多个线程之间共用。
/// </remarks>
[ExperimentalApi(Reason = "Vector drawing covers what the framework draws today (paths, solid and linear brushes); its surface may still change")]
public abstract class Brush
{
    private protected Brush()
    {
    }

    /// <summary>
    /// 第 <paramref name="y"/> 行从第 <paramref name="x"/> 列起、长度为 <paramref name="colors"/> 的一段像素的颜色
    /// （按像素中心取样）。
    /// </summary>
    internal abstract void GetColors(int x, int y, Span<Rgba32> colors);
}
