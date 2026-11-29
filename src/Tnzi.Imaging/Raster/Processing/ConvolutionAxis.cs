namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一个方向上的一维卷积：每个输出位置从哪一段连续的源像素取样（窗口）、每个取多少权重。
/// </summary>
/// <remarks>
/// <para>
/// 缩放与（小 sigma 的）高斯模糊共用这一抽象：两者都是「输出位置 i 的值 = 若干源像素的加权和」，
/// 区别只在中心落在哪、核是什么形状、多宽。
/// </para>
/// <para>
/// <b>边缘夹取</b>：落在源范围之外的取样点按最近的边缘像素算（边缘像素向外无限延伸），
/// 越界取样点的权重并到边缘像素上，于是每个输出位置的窗口总在源范围之内、长度不超过源长度，
/// 卷积循环里不需要任何越界判断；核比源（或选区）还宽时照样成立。每个位置的权重归一化到总和为 1，
/// 常数输入的输出仍是同一个常数。
/// </para>
/// <para>
/// <b>权重按需计算，不建整张表</b>：窗口有重叠（缩小 n 倍时每个窗口约 4n 个源像素），
/// 「输出长度 × 窗口长度」的表加起来约是源长度的 4 倍个 float。对一张 1 像素宽、几千万像素高的图，
/// 这张纵向表比图本身还大好几倍。所以这里只给出窗口与单个位置的权重，由调用方按需取、用完即弃；
/// 每个位置的窗口长度不超过 <see cref="MaxTapCount"/>，调用方据此分配一个可复用的缓冲。
/// </para>
/// </remarks>
internal abstract class ConvolutionAxis
{
    /// <summary>
    /// 新建一条轴。
    /// </summary>
    /// <param name="sourceLength">源长度，至少 1。</param>
    /// <param name="outputLength">输出长度，至少 1。</param>
    /// <param name="maxTapCount">任一输出位置窗口长度的上界（已夹到源长度以内）。</param>
    protected ConvolutionAxis(int sourceLength, int outputLength, int maxTapCount)
    {
        SourceLength = sourceLength;
        OutputLength = outputLength;
        MaxTapCount = maxTapCount;
    }

    /// <summary>源长度（像素）。</summary>
    public int SourceLength { get; }

    /// <summary>输出长度（像素）。</summary>
    public int OutputLength { get; }

    /// <summary>任一输出位置窗口长度的上界。</summary>
    public int MaxTapCount { get; }

    /// <summary>输出位置 <paramref name="index"/> 的窗口 [Start, Start + Count)。</summary>
    public abstract (int Start, int Count) Window(int index);

    /// <summary>
    /// 输出位置 <paramref name="index"/> 的权重（与窗口一一对应，总和为 1）。
    /// </summary>
    /// <param name="index">输出位置。</param>
    /// <param name="weights">长度恰好等于窗口长度的缓冲。</param>
    public abstract void GetWeights(int index, Span<float> weights);

    /// <summary>
    /// 把一个取样点夹到源范围内：越界的取样点读最近的边缘像素，它的权重也就并到那个边缘像素上。
    /// </summary>
    protected int ClampToSource(long tap) => (int)Math.Clamp(tap, 0, SourceLength - 1);

    /// <summary>归一化：权重之和为 1。和不为正（只可能在极端浮点情形下出现）时改为最近邻，避免除以零。</summary>
    protected static void Normalize(Span<float> weights, double sum, int nearest)
    {
        if (sum > 0d && double.IsFinite(sum))
        {
            var inverse = (float)(1d / sum);
            for (var k = 0; k < weights.Length; k++)
            {
                weights[k] *= inverse;
            }

            return;
        }

        weights.Clear();
        weights[Math.Clamp(nearest, 0, weights.Length - 1)] = 1f;
    }
}
