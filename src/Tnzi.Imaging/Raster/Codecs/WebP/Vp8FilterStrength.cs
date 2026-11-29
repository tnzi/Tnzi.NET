namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 一类宏块（段 × 是否 B_PRED）的环路滤波参数（RFC 6386 第 15.2 节与第 15.3 节）。
/// </summary>
/// <param name="EdgeLimit">子块边缘的边界阈值 2 × level + interior；宏块边缘再加 4。0 表示不滤波。</param>
/// <param name="InteriorLimit">内部差值阈值（由强度与锐度得出），至少 1。</param>
/// <param name="HighEdgeVarianceThreshold">高边缘方差阈值：关键帧上 level ≥ 40 为 2，≥ 15 为 1，否则 0。</param>
internal readonly record struct Vp8FilterStrength(int EdgeLimit, int InteriorLimit, int HighEdgeVarianceThreshold)
{
    /// <summary>滤波强度上限（6 位）。</summary>
    private const int MaxLevel = 63;

    /// <summary>锐度大于这个值时内部阈值右移 2 位，否则右移 1 位（RFC 6386 第 15.2 节）。</summary>
    private const int StrongSharpness = 4;

    /// <summary>内部阈值的上限是 9 - 锐度。</summary>
    private const int InteriorCeiling = 9;

    /// <summary>高边缘方差阈值取 2 的强度下限（关键帧）。</summary>
    private const int HighVarianceLevel2 = 40;

    /// <summary>高边缘方差阈值取 1 的强度下限（关键帧）。</summary>
    private const int HighVarianceLevel1 = 15;

    /// <summary>不滤波。</summary>
    public static Vp8FilterStrength None => default;

    /// <summary>
    /// 算出 [段][是否 B_PRED] 共 8 组参数。帧级强度为 0 时全部为 <see cref="None"/>。
    /// </summary>
    /// <returns>下标为 <c>segment * 2 + (isSubblockPredicted ? 1 : 0)</c>。</returns>
    public static Vp8FilterStrength[] ForSegments(Vp8SegmentHeader segmentation, Vp8FilterHeader filter)
    {
        var result = new Vp8FilterStrength[Vp8SegmentHeader.SegmentCount * 2];
        if (filter.Level == 0)
        {
            return result;
        }

        for (var s = 0; s < Vp8SegmentHeader.SegmentCount; s++)
        {
            var baseLevel = filter.Level;
            if (segmentation.Enabled)
            {
                baseLevel = segmentation.AbsoluteValues ? segmentation.FilterLevels[s] : baseLevel + segmentation.FilterLevels[s];
            }

            for (var subblock = 0; subblock <= 1; subblock++)
            {
                var level = baseLevel;
                if (filter.UseDeltas)
                {
                    // 关键帧的宏块都是帧内的（参考帧增量第 0 项），B_PRED 宏块再加模式增量第 0 项
                    level += filter.ReferenceDeltas[0];
                    if (subblock == 1)
                    {
                        level += filter.ModeDeltas[0];
                    }
                }

                result[(s * 2) + subblock] = Compute(Math.Clamp(level, 0, MaxLevel), filter.Sharpness);
            }
        }

        return result;
    }

    private static Vp8FilterStrength Compute(int level, int sharpness)
    {
        if (level == 0)
        {
            return None;
        }

        var interior = level;
        if (sharpness > 0)
        {
            interior >>= sharpness > StrongSharpness ? 2 : 1;
            interior = Math.Min(interior, InteriorCeiling - sharpness);
        }

        interior = Math.Max(interior, 1);
        var hev = level >= HighVarianceLevel2 ? 2 : level >= HighVarianceLevel1 ? 1 : 0;
        return new Vp8FilterStrength((2 * level) + interior, interior, hev);
    }
}
