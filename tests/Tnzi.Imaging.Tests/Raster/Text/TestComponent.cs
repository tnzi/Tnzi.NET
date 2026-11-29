namespace Tnzi.Imaging.Tests;

/// <summary>
/// 组合字形里的一个分量。
/// </summary>
/// <param name="Glyph">分量引用的字形编号。</param>
/// <param name="Argument1">x 偏移，或（<see cref="XyValues"/> 为假时）组合字形里已有的点号。</param>
/// <param name="Argument2">y 偏移，或分量里的点号。</param>
internal sealed record TestComponent(int Glyph, int Argument1 = 0, int Argument2 = 0)
{
    /// <summary>参数是偏移（真）还是对齐的点号（假）。</summary>
    public bool XyValues { get; init; } = true;

    /// <summary>参数总是写成 16 位（即使放得进 8 位）。</summary>
    public bool ForceWords { get; init; }

    /// <summary>统一缩放。</summary>
    public float? Scale { get; init; }

    /// <summary>x、y 分别缩放。</summary>
    public (float X, float Y)? XyScale { get; init; }

    /// <summary>完整的 2×2 变换。</summary>
    public (float XScale, float Scale01, float Scale10, float YScale)? TwoByTwo { get; init; }

    /// <summary>SCALED_COMPONENT_OFFSET：偏移也随变换缩放。</summary>
    public bool ScaledOffset { get; init; }

    /// <summary>UNSCALED_COMPONENT_OFFSET。</summary>
    public bool UnscaledOffset { get; init; }
}
