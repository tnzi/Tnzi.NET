namespace Tnzi.Imaging.Raster;

/// <summary>
/// 精确的离散高斯核（不缩放，输出长度等于源长度），用于小 sigma 的模糊。
/// </summary>
/// <remarks>
/// 核截断在 3σ：之外的权重合计不到 0.3%，8 位输出上看不出差别。窗口长度 2·ceil(3σ) + 1 随 sigma 线性增长，
/// 所以只用于 sigma 小于 <see cref="BoxBlur.MinSigma"/> 的情形；更大的 sigma 走开销与 sigma 无关的三次盒式模糊。
/// </remarks>
internal sealed class GaussianAxis : ConvolutionAxis
{
    /// <summary>核截断在几个 σ 处。</summary>
    private const double RadiusInSigmas = 3d;

    private readonly double[] _kernel;
    private readonly int _radius;

    /// <summary>
    /// 新建一条高斯轴。
    /// </summary>
    /// <param name="length">长度，至少 1。</param>
    /// <param name="sigma">标准差（像素），必须为正且小于 <see cref="BoxBlur.MinSigma"/>。</param>
    public GaussianAxis(int length, float sigma)
        : base(length, length, Math.Min(length, (2 * Radius(sigma)) + 1))
    {
        _radius = Radius(sigma);
        var twoSigmaSquared = 2d * sigma * sigma;

        _kernel = new double[(2 * _radius) + 1];
        for (var k = -_radius; k <= _radius; k++)
        {
            // k = 0 单独给 1：sigma 极小时 2σ² 会下溢成 0，0/0 是 NaN。
            _kernel[k + _radius] = k == 0 ? 1d : Math.Exp(-((double)k * k) / twoSigmaSquared);
        }
    }

    /// <inheritdoc />
    public override (int Start, int Count) Window(int index)
    {
        var start = ClampToSource((long)index - _radius);
        return (start, ClampToSource((long)index + _radius) - start + 1);
    }

    /// <inheritdoc />
    public override void GetWeights(int index, Span<float> weights)
    {
        var start = ClampToSource((long)index - _radius);
        weights.Clear();

        double sum = 0;
        for (var k = -_radius; k <= _radius; k++)
        {
            var weight = _kernel[k + _radius];
            weights[ClampToSource((long)index + k) - start] += (float)weight;
            sum += weight;
        }

        Normalize(weights, sum, index - start);
    }

    private static int Radius(float sigma)
    {
        if (!(sigma > 0f) || sigma >= BoxBlur.MinSigma)
        {
            // 内部不变量：大 sigma 走盒式模糊；放过去，核宽就随调用方给的 sigma 线性增长。
            throw new ArgumentOutOfRangeException(nameof(sigma), sigma, $"The exact Gaussian kernel is only used below sigma {BoxBlur.MinSigma}.");
        }

        return (int)Math.Ceiling(RadiusInSigmas * sigma);
    }
}
