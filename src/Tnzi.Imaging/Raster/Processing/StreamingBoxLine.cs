namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一遍横向盒式滤波（边缘夹取、宽 2r + 1），沿一行流式进行：一段一段地推入输入，能算出的输出随即取走。
/// </summary>
/// <remarks>
/// <para>
/// 输出 i = (1 / (2r + 1))·Σ_{j=i-r}^{i+r} 输入[clamp(j)]，用滑动和计算：每输出一个只加进一个、减去一个，
/// 开销与 r 无关。滑动和用 double 累加（一行可能有几千万像素），运算顺序与 <see cref="StreamingBoxFilter"/> 相同：
/// 第一个输出的和是 (r + 1) 份第 0 个输入加上第 1..r 个，之后每步加上「进窗口的减去出窗口的」（单精度相减）。
/// </para>
/// <para>
/// <b>内存</b>：只保留滑动和还要减去的那 2r + 1 个输入和最近一次推入的那一段，与行有多长无关。
/// 若把整行先放进一个浮点缓冲再滤，一张 1 像素高、4000 万像素宽的图每个缓冲就是 640 MB，
/// 三遍来回倒还要两个；而同样像素数的方图一行只有几十 KB。缓冲随行宽而不是随像素数增长，
/// 内存就取决于图的宽高比，一张压缩后只有几 KB 的细长图就能让一次模糊吃掉一个多 GB。
/// </para>
/// <para>
/// 调用方必须每推入一段就把能取的输出全部取走，再推下一段：窗口只留得下那么多输入。
/// </para>
/// </remarks>
internal sealed class StreamingBoxLine
{
    private readonly int _radius;
    private readonly int _maxPush;
    private readonly double _scale;
    private readonly Vector4[] _window;
    private int _length;
    private int _windowStart;
    private int _received;
    private int _emitted;
    private double _r;
    private double _g;
    private double _b;
    private double _a;

    /// <summary>
    /// 新建一遍滤波。
    /// </summary>
    /// <param name="radius">盒半径 r，至少 0。</param>
    /// <param name="maxPush">每次最多推入多少个输入。</param>
    public StreamingBoxLine(int radius, int maxPush)
    {
        _radius = radius;
        _maxPush = maxPush;
        _scale = 1d / ((2d * radius) + 1d);
        _window = new Vector4[checked(maxPush + (2 * radius) + 2)];
    }

    /// <summary>开始一行新的输入。</summary>
    /// <param name="length">这一行的输入个数，至少 1。</param>
    public void Reset(int length)
    {
        _length = length;
        _windowStart = 0;
        _received = 0;
        _emitted = 0;
    }

    /// <summary>推入接下来的一段输入（至多构造时给的个数）。</summary>
    public void Push(ReadOnlySpan<Vector4> values)
    {
        if (values.Length > _maxPush || (long)_received + values.Length > _length)
        {
            throw new InvalidOperationException("The pushed segment is longer than the filter accepts or than the rest of the line.");
        }

        if (_received - _windowStart + values.Length > _window.Length)
        {
            // 丢掉滑动和再也用不到的输入：下一步要减去的是第 max(已输出 - 1 - r, 0) 个。
            var keepFrom = Math.Max(_emitted - 1 - _radius, 0);
            var kept = _received - keepFrom;
            if (kept + values.Length > _window.Length)
            {
                throw new InvalidOperationException("The outputs of the previous segment were not all taken before pushing the next one.");
            }

            _window.AsSpan(keepFrom - _windowStart, kept).CopyTo(_window);
            _windowStart = keepFrom;
        }

        values.CopyTo(_window.AsSpan(_received - _windowStart));
        _received += values.Length;
    }

    /// <summary>
    /// 取走已经算得出来的输出（窗口最右边那个输入已推入的），至多 <paramref name="output"/> 的长度个。
    /// </summary>
    /// <returns>取到的个数；0 表示要先推入更多输入（或这一行已经全部输出）。</returns>
    public int Take(Span<Vector4> output)
    {
        // 第 e 个输出算得出来，当且仅当它窗口最右边的输入第 min(e + r, 末尾) 个已推入：
        // 整行都推入了就全部算得出来，否则 e 最多到「已推入 - r - 1」。
        var available = _received == _length ? _length - _emitted : Math.Max(_received - _radius - _emitted, 0);
        var count = Math.Min(available, output.Length);
        if (count == 0)
        {
            return 0;
        }

        var start = 0;
        if (_emitted == 0)
        {
            Initialize();
            output[0] = Output();
            _emitted = 1;
            start = 1;
        }

        var last = _length - 1;
        var window = _window;
        var offset = _windowStart;
        var radius = _radius;
        var scale = _scale;
        double r = _r, g = _g, b = _b, a = _a;
        var emitted = _emitted;
        for (var k = start; k < count; k++, emitted++)
        {
            var change = window[(int)Math.Min((long)emitted + radius, last) - offset] - window[Math.Max(emitted - 1 - radius, 0) - offset];
            (r, g, b, a) = (r + change.X, g + change.Y, b + change.Z, a + change.W);
            output[k] = new Vector4((float)(r * scale), (float)(g * scale), (float)(b * scale), (float)(a * scale));
        }

        (_r, _g, _b, _a) = (r, g, b, a);
        _emitted = emitted;
        return count;
    }

    /// <summary>当前滑动和对应的输出。</summary>
    private Vector4 Output() => new((float)(_r * _scale), (float)(_g * _scale), (float)(_b * _scale), (float)(_a * _scale));

    /// <summary>第一个输出的窗口和：(r + 1) 份第 0 个输入（左边夹取），加上第 1..r 个（越过右端的部分按最后一个算）。</summary>
    private void Initialize()
    {
        var last = _length - 1;
        var first = At(0);
        (_r, _g, _b, _a) = (first.X * (_radius + 1d), first.Y * (_radius + 1d), first.Z * (_radius + 1d), first.W * (_radius + 1d));
        for (var j = 1; j <= Math.Min(_radius, last); j++)
        {
            var value = At(j);
            (_r, _g, _b, _a) = (_r + value.X, _g + value.Y, _b + value.Z, _a + value.W);
        }

        if (_radius > last)
        {
            var copies = (double)_radius - last;
            var edge = At(last);
            (_r, _g, _b, _a) = (_r + (edge.X * copies), _g + (edge.Y * copies), _b + (edge.Z * copies), _a + (edge.W * copies));
        }
    }

    /// <summary>第 <paramref name="index"/> 个输入（必须仍在窗口里）。</summary>
    private Vector4 At(int index) => _window[index - _windowStart];
}
