namespace Tnzi.Imaging.Raster;

/// <summary>
/// Catmull-Rom 重采样（Mitchell-Netravali 族里 B = 0、C = 0.5 的那一个）的一维卷积。
/// </summary>
/// <remarks>
/// <para>
/// 像素中心对齐：输出像素 i 的中心 (i + 0.5) 映射回源坐标 (i + 0.5)·源/输出 - 0.5（源像素 j 的中心在 j）。
/// </para>
/// <para>
/// 缩小时核按缩小倍数横向拉宽（支撑半径 2·倍数），每个输出像素对它覆盖的整块源像素做低通，
/// 而不是只在中心附近点采样。放大时核不拉宽。
/// </para>
/// <para>
/// 窗口长度约为 4·倍数：倍数受 <see cref="MaxScale"/> 限制，更大的缩小由调用方先做整数倍的块平均
/// （见 <see cref="BoxShrink"/>），所以窗口、权重缓冲与纵向环形缓冲都是有界的常数大小。
/// </para>
/// </remarks>
internal sealed class CatmullRomAxis : ConvolutionAxis
{
    /// <summary>
    /// 直接卷积允许的最大缩小倍数：窗口最多 4·16 + 1 = 65 个源像素。
    /// </summary>
    public const double MaxScale = 16d;

    /// <summary>Catmull-Rom 核的半径（未缩放时）：|x| ≥ 2 处核为零。</summary>
    private const double Radius = 2d;

    private readonly double _scale;
    private readonly double _filterScale;
    private readonly double _support;

    /// <summary>
    /// 新建一条 Catmull-Rom 轴。
    /// </summary>
    /// <param name="sourceLength">源长度，至少 1。</param>
    /// <param name="outputLength">输出长度，至少 1；源/输出不得超过 <see cref="MaxScale"/>。</param>
    public CatmullRomAxis(int sourceLength, int outputLength)
        : base(sourceLength, outputLength, MaxTaps(sourceLength, outputLength))
    {
        _scale = (double)sourceLength / outputLength;
        _filterScale = Math.Max(_scale, 1d);
        _support = Radius * _filterScale;
    }

    /// <inheritdoc />
    public override (int Start, int Count) Window(int index)
    {
        var (first, last) = Taps(index, out _);
        var start = ClampToSource(first);
        return (start, ClampToSource(last) - start + 1);
    }

    /// <inheritdoc />
    public override void GetWeights(int index, Span<float> weights)
    {
        var (first, last) = Taps(index, out var center);
        var start = ClampToSource(first);
        weights.Clear();

        double sum = 0;
        for (var tap = first; tap <= last; tap++)
        {
            var weight = Kernel((tap - center) / _filterScale);
            weights[ClampToSource(tap) - start] += (float)weight;
            sum += weight;
        }

        Normalize(weights, sum, ClampToSource((long)Math.Round(center)) - start);
    }

    /// <summary>
    /// 窗口长度的上界：开区间 (中心 - 支撑, 中心 + 支撑) 里的整数不超过 ceil(2·支撑) 个，并入边缘后不超过源长度。
    /// </summary>
    private static int MaxTaps(int sourceLength, int outputLength)
    {
        var scale = (double)sourceLength / outputLength;
        if (scale > MaxScale)
        {
            // 内部不变量：调用方先做整数倍的块平均。这里放过去，窗口与缓冲就随倍数无界增长。
            throw new ArgumentException($"A {sourceLength} to {outputLength} reduction must be pre-shrunk below {MaxScale}x.");
        }

        return (int)Math.Min(sourceLength, Math.Ceiling(2d * Radius * Math.Max(scale, 1d)) + 1d);
    }

    /// <summary>输出位置 <paramref name="index"/> 未夹取的取样点范围 [first, last] 与它在源坐标里的中心。</summary>
    private (long First, long Last) Taps(int index, out double center)
    {
        center = ((index + 0.5d) * _scale) - 0.5d;
        return ((long)Math.Floor(center - _support) + 1, (long)Math.Ceiling(center + _support) - 1);
    }

    /// <summary>
    /// Catmull-Rom 三次卷积核（Mitchell-Netravali 公式取 B = 0、C = 0.5）。
    /// </summary>
    /// <remarks>
    /// |x| &lt; 1：1.5|x|³ - 2.5|x|² + 1；1 ≤ |x| &lt; 2：-0.5|x|³ + 2.5|x|² - 4|x| + 2；其余为 0。
    /// 它在整数点上取 0 / 1（不缩放时原样经过原像素），整数间距的取样总和恒为 1。
    /// </remarks>
    private static double Kernel(double x)
    {
        x = Math.Abs(x);
        if (x < 1d)
        {
            return (((1.5d * x) - 2.5d) * x * x) + 1d;
        }

        if (x < 2d)
        {
            return (((((-0.5d * x) + 2.5d) * x) - 4d) * x) + 2d;
        }

        return 0d;
    }
}
