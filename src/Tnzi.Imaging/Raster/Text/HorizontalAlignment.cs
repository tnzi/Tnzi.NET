namespace Tnzi.Imaging.Raster;

/// <summary>
/// 文字的水平对齐：给定的原点落在文字行的哪一侧。
/// </summary>
public enum HorizontalAlignment
{
    /// <summary>原点在文字的左边缘（第一个字的笔位起点）。</summary>
    Left,

    /// <summary>原点在文字宽度（各字前进宽度之和）的中点。</summary>
    Center,

    /// <summary>原点在文字的右边缘（最后一个字前进之后的笔位）。</summary>
    Right
}
