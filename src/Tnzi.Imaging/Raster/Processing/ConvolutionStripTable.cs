namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一条输出列带的横向权重：每个输出列的窗口（相对列带用到的第一个源列）与权重。
/// </summary>
/// <remarks>
/// 缓冲按「列带宽 × 最长窗口」分配一次，换条带时复用；列带宽由 <see cref="SeparableConvolution"/> 按预算选定，
/// 所以表的大小与输出有多宽无关。
/// </remarks>
internal sealed class ConvolutionStripTable
{
    private readonly int _maxTaps;
    private readonly int[] _starts;
    private readonly int[] _counts;
    private readonly float[] _weights;

    /// <summary>
    /// 为最多 <paramref name="capacity"/> 个输出列、每列最多 <paramref name="maxTaps"/> 个权重分配缓冲。
    /// </summary>
    public ConvolutionStripTable(int capacity, int maxTaps)
    {
        _maxTaps = maxTaps;
        _starts = new int[capacity];
        _counts = new int[capacity];
        _weights = new float[checked(capacity * maxTaps)];
    }

    /// <summary>这条列带横向取样用到的第一个源列（区域坐标）。</summary>
    public int SourceStart { get; private set; }

    /// <summary>这条列带横向取样用到的最后一个源列之后（区域坐标）。</summary>
    public int SourceEnd { get; private set; }

    /// <summary>装入输出列 [<paramref name="stripStart"/>, +<paramref name="width"/>) 的窗口与权重。</summary>
    public void Load(ConvolutionAxis axis, int stripStart, int width)
    {
        var sourceStart = int.MaxValue;
        var sourceEnd = 0;
        for (var i = 0; i < width; i++)
        {
            var (start, count) = axis.Window(stripStart + i);
            _starts[i] = start;
            _counts[i] = count;
            axis.GetWeights(stripStart + i, _weights.AsSpan(i * _maxTaps, count));
            sourceStart = Math.Min(sourceStart, start);
            sourceEnd = Math.Max(sourceEnd, start + count);
        }

        for (var i = 0; i < width; i++)
        {
            _starts[i] -= sourceStart;
        }

        SourceStart = sourceStart;
        SourceEnd = sourceEnd;
    }

    /// <summary>列带里第 <paramref name="index"/> 个输出列的窗口起点（相对 <see cref="SourceStart"/>）。</summary>
    public int ColumnStart(int index) => _starts[index];

    /// <summary>列带里第 <paramref name="index"/> 个输出列的权重。</summary>
    public ReadOnlySpan<float> ColumnWeights(int index) => _weights.AsSpan(index * _maxTaps, _counts[index]);
}
