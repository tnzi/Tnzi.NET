namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一遍纵向盒式滤波（边缘夹取、宽 2r + 1），按行流式进行：一行一行地推入输入，能算出的输出行随即取走。
/// </summary>
/// <remarks>
/// <para>
/// 同时处理一条列带的若干列（每行是 <c>width</c> 个预乘像素）。输出行 y = (1 / (2r + 1))·Σ_{j=y-r}^{y+r} 输入[clamp(j)]，
/// 用滑动和计算：每输出一行只加进一行、减去一行，开销与 r 无关。滑动和用 double 累加：
/// 一列可能有几千万行，单精度的「加一个、减一个」走那么多步会把舍入误差攒到看得见。
/// </para>
/// <para>
/// 只保留最近 min(2r + 2, 长度) 行输入（滑动和要减去的最老一行就在其中）和最后一行（底边夹取时反复用到），
/// 所以内存与列带宽 × 盒宽成正比，与列有多高无关：一张 1 像素宽、几千万像素高的图也只用几 KB。
/// 调用方必须每推入一行就把能取的输出全部取走，环形缓冲才不会覆盖还要用的行。
/// </para>
/// </remarks>
internal sealed class StreamingBoxFilter
{
    private readonly int _length;
    private readonly int _radius;
    private readonly int _ringRows;
    private readonly int _capacity;
    private readonly double _scale;
    private readonly Vector4[] _ring;
    private readonly Vector4[] _lastRow;
    private readonly double[] _sum;
    private int _width;
    private int _received;
    private int _emitted;

    /// <summary>
    /// 新建一遍滤波。
    /// </summary>
    /// <param name="length">列长（输入行数），至少 1。</param>
    /// <param name="radius">盒半径 r，至少 0。</param>
    /// <param name="capacity">最宽的列带。</param>
    public StreamingBoxFilter(int length, int radius, int capacity)
    {
        _length = length;
        _radius = radius;
        _ringRows = RingRows(length, radius);
        _capacity = capacity;
        _scale = 1d / ((2d * radius) + 1d);
        _ring = new Vector4[checked(_ringRows * capacity)];
        _lastRow = new Vector4[capacity];
        _sum = new double[checked(capacity * 4)];
    }

    /// <summary>这一遍要保留多少行输入。</summary>
    public static int RingRows(int length, int radius) => (int)Math.Min(length, (2L * radius) + 2);

    /// <summary>开始一条新的列带。</summary>
    /// <param name="width">列带宽，不超过构造时的容量。</param>
    public void Reset(int width)
    {
        _width = Math.Min(width, _capacity);
        _received = 0;
        _emitted = 0;
    }

    /// <summary>推入下一行输入（长度为列带宽）。</summary>
    public void Push(ReadOnlySpan<Vector4> row)
    {
        if (_received >= _length)
        {
            throw new InvalidOperationException("All rows of the column have already been pushed.");
        }

        row[.._width].CopyTo(_ring.AsSpan((_received % _ringRows) * _capacity, _width));
        if (_received == _length - 1)
        {
            row[.._width].CopyTo(_lastRow);
        }

        _received++;
    }

    /// <summary>
    /// 若下一行输出已经算得出来（它窗口里最下面那一行已推入），把它写进 <paramref name="output"/>。
    /// </summary>
    /// <param name="output">长度至少为列带宽。</param>
    /// <param name="index">取到的输出行号。</param>
    /// <returns>取到了一行。</returns>
    public bool TryTake(Span<Vector4> output, out int index)
    {
        index = _emitted;
        if (_emitted >= _length || Math.Min((long)_emitted + _radius, _length - 1) >= _received)
        {
            return false;
        }

        var sum = _sum.AsSpan(0, _width * 4);
        if (_emitted == 0)
        {
            Initialize(sum);
        }
        else
        {
            var entering = Row((int)Math.Min((long)_emitted + _radius, _length - 1));
            var leaving = Row((int)Math.Max((long)_emitted - 1 - _radius, 0));
            for (var x = 0; x < entering.Length; x++)
            {
                Add(sum, x, entering[x] - leaving[x], 1d);
            }
        }

        for (var x = 0; x < _width; x++)
        {
            var i = x * 4;
            output[x] = new Vector4((float)(sum[i] * _scale), (float)(sum[i + 1] * _scale), (float)(sum[i + 2] * _scale), (float)(sum[i + 3] * _scale));
        }

        _emitted++;
        return true;
    }

    /// <summary>第一行输出的窗口和：(r + 1) 份第 0 行（顶边夹取），加上第 1..r 行（越过底边的部分按最后一行算）。</summary>
    private void Initialize(Span<double> sum)
    {
        sum.Clear();
        var first = Row(0);
        for (var x = 0; x < first.Length; x++)
        {
            Add(sum, x, first[x], _radius + 1d);
        }

        var lastIndex = _length - 1;
        for (var j = 1; j <= Math.Min(_radius, lastIndex); j++)
        {
            var row = Row(j);
            for (var x = 0; x < row.Length; x++)
            {
                Add(sum, x, row[x], 1d);
            }
        }

        if (_radius > lastIndex)
        {
            var last = Row(lastIndex);
            var copies = (double)_radius - lastIndex;
            for (var x = 0; x < last.Length; x++)
            {
                Add(sum, x, last[x], copies);
            }
        }
    }

    /// <summary>把 <paramref name="value"/> × <paramref name="factor"/> 加到第 <paramref name="x"/> 列的四个通道和上。</summary>
    private static void Add(Span<double> sum, int x, Vector4 value, double factor)
    {
        var i = x * 4;
        sum[i] += value.X * factor;
        sum[i + 1] += value.Y * factor;
        sum[i + 2] += value.Z * factor;
        sum[i + 3] += value.W * factor;
    }

    /// <summary>第 <paramref name="index"/> 行输入（必须仍在环形缓冲里，或是最后一行）。</summary>
    private ReadOnlySpan<Vector4> Row(int index) =>
        index == _length - 1 && _received == _length
            ? _lastRow.AsSpan(0, _width)
            : _ring.AsSpan((index % _ringRows) * _capacity, _width);
}
