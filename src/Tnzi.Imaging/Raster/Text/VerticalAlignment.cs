namespace Tnzi.Imaging.Raster;

/// <summary>
/// 文字的垂直对齐：给定的原点落在文字行框的哪个位置。
/// </summary>
/// <remarks>
/// 行框从上升线（ascender）到下降线（descender），与字形实际有没有墨迹无关：
/// 同一字体里任何字符的行框都一样高，逐字绘制时各字的基线因此对得齐。
/// </remarks>
public enum VerticalAlignment
{
    /// <summary>原点在行框的顶边（上升线）。</summary>
    Top,

    /// <summary>原点在上升线与下降线的正中。</summary>
    Center,

    /// <summary>原点在行框的底边（下降线）。</summary>
    Bottom
}
