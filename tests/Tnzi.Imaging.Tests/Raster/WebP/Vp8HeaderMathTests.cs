using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 帧头数值到反量化步长与环路滤波参数的换算（RFC 6386 第 14.1 节、第 15.2 节）。
/// </summary>
/// <remarks>
/// libwebp 的编码器从不写出模式 / 参考帧增量，也只用绝对值的段参数，所以这些分支没有真实样本可比，
/// 这里按规范的公式逐项手算期望值。
/// </remarks>
public class Vp8HeaderMathTests
{
    private static readonly Vp8SegmentHeader NoSegments = new(false, false, true, new int[4], new int[4], [255, 255, 255]);

    [Fact]
    public void Dequantization_AtIndexZero_AppliesTheY2Floor()
    {
        var steps = Vp8DequantFactors.ForSegments(NoSegments, new Vp8QuantIndices(0, 0, 0, 0, 0, 0));

        steps[0].ShouldBe(new Vp8DequantFactors(Y1Dc: 4, Y1Ac: 4, Y2Dc: 8, Y2Ac: 8, UvDc: 4, UvAc: 4));
        steps.ShouldAllBe(s => s == steps[0]);
    }

    [Fact]
    public void Dequantization_AtTheTop_ScalesY2AndCapsChromaDc()
    {
        var steps = Vp8DequantFactors.ForSegments(NoSegments, new Vp8QuantIndices(127, 15, 15, 15, 15, 15));

        // Y2 AC = 284 × 155 / 100；色度 DC 的索引封顶在 117（步长 132）
        steps[0].ShouldBe(new Vp8DequantFactors(Y1Dc: 157, Y1Ac: 284, Y2Dc: 314, Y2Ac: 440, UvDc: 132, UvAc: 284));
    }

    [Fact]
    public void Dequantization_AppliesEachComponentDelta()
    {
        var steps = Vp8DequantFactors.ForSegments(NoSegments, new Vp8QuantIndices(60, 15, 10, -15, 10, -3));

        steps[0].ShouldBe(new Vp8DequantFactors(Y1Dc: 70, Y1Ac: 70, Y2Dc: 65 * 2, Y2Ac: 75, UvDc: 65, UvAc: 64));
    }

    [Fact]
    public void Dequantization_WithSegmentDeltas_ClampsBelowZero()
    {
        var segments = new Vp8SegmentHeader(true, true, false, [-70, 0, -20, 100], new int[4], [255, 255, 255]);

        var steps = Vp8DequantFactors.ForSegments(segments, new Vp8QuantIndices(60, 0, 0, 0, 0, 0));

        steps[0].Y1Ac.ShouldBe(4);    // 60 - 70 → 0
        steps[1].Y1Ac.ShouldBe(70);   // 60
        steps[2].ShouldBe(new Vp8DequantFactors(Y1Dc: 37, Y1Ac: 44, Y2Dc: 74, Y2Ac: 68, UvDc: 37, UvAc: 44));
        steps[3].Y1Ac.ShouldBe(284);  // 160 → 127
    }

    [Fact]
    public void FilterStrength_FrameLevelZero_DisablesFilteringEverywhere()
    {
        var segments = new Vp8SegmentHeader(true, true, true, new int[4], [10, 20, 30, 40], [255, 255, 255]);

        Vp8FilterStrength.ForSegments(segments, Filter(level: 0, sharpness: 0)).ShouldAllBe(s => s == Vp8FilterStrength.None);
    }

    [Theory]
    [InlineData(32, 0, 96, 32, 1)]
    [InlineData(40, 5, 84, 4, 2)]   // 40 >> 2 = 10，封顶 9 - 5 = 4
    [InlineData(10, 2, 25, 5, 0)]   // 10 >> 1 = 5，封顶 9 - 2 = 7
    [InlineData(1, 7, 3, 1, 0)]     // 1 >> 2 = 0，内部阈值至少为 1
    [InlineData(14, 0, 42, 14, 0)]
    [InlineData(15, 0, 45, 15, 1)]
    [InlineData(39, 0, 117, 39, 1)]
    public void FilterStrength_FollowsLevelAndSharpness(int level, int sharpness, int edgeLimit, int interior, int hev)
    {
        var strengths = Vp8FilterStrength.ForSegments(NoSegments, Filter(level, sharpness));

        strengths.ShouldAllBe(s => s == new Vp8FilterStrength(edgeLimit, interior, hev));
    }

    [Fact]
    public void FilterStrength_AppliesTheIntraAndSubblockModeDeltas()
    {
        var filter = new Vp8FilterHeader(false, 20, 0, true, [-5, 9, 9, 9], [10, 9, 9, 9]);

        var strengths = Vp8FilterStrength.ForSegments(NoSegments, filter);

        strengths[0].ShouldBe(new Vp8FilterStrength(45, 15, 1));   // 16×16 宏块：20 - 5
        strengths[1].ShouldBe(new Vp8FilterStrength(75, 25, 1));   // B_PRED 宏块：20 - 5 + 10
    }

    [Fact]
    public void FilterStrength_PerSegment_InDeltaAndAbsoluteModes()
    {
        var deltas = new Vp8SegmentHeader(true, true, false, new int[4], [-30, 0, 10, 50], [255, 255, 255]);
        var absolute = deltas with { AbsoluteValues = true, FilterLevels = [0, 5, 63, 70] };

        var fromDeltas = Vp8FilterStrength.ForSegments(deltas, Filter(level: 20, sharpness: 0));
        var fromAbsolute = Vp8FilterStrength.ForSegments(absolute, Filter(level: 20, sharpness: 0));

        fromDeltas[0].ShouldBe(Vp8FilterStrength.None);                 // 20 - 30 → 0
        fromDeltas[2].ShouldBe(new Vp8FilterStrength(60, 20, 1));
        fromDeltas[4].ShouldBe(new Vp8FilterStrength(90, 30, 1));
        fromDeltas[6].ShouldBe(new Vp8FilterStrength(189, 63, 2));     // 70 → 63
        fromAbsolute[0].ShouldBe(Vp8FilterStrength.None);
        fromAbsolute[2].ShouldBe(new Vp8FilterStrength(15, 5, 0));
        fromAbsolute[4].ShouldBe(new Vp8FilterStrength(189, 63, 2));
        fromAbsolute[6].ShouldBe(new Vp8FilterStrength(189, 63, 2));
    }

    private static Vp8FilterHeader Filter(int level, int sharpness) => new(false, level, sharpness, false, new int[4], new int[4]);
}
