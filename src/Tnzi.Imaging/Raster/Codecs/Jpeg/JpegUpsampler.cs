namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 把一个分量的样本平面放大到图片分辨率，一次一行。
/// </summary>
/// <remarks>
/// <para>
/// 色度水平减半（2×1）、水平垂直都减半（2×2）与只有垂直减半（1×2）这三种最常见的情形用「三角」插值：
/// 每个输出样本取最近的输入样本 3/4、次近的 1/4（二维时 9/16、3/16、3/16、1/16），
/// 输入样本被看作位于它覆盖的两个输出样本中间（JFIF 的居中采样位置）。舍入偏置交替取值，避免整幅图系统性地偏亮或偏暗。
/// 这是 libjpeg 系解码器的默认上采样，用它可以让解码结果与它们只差几个灰度级。
/// </para>
/// <para>
/// 其它整数倍率按最近样本复制；非整数倍率（例如 Hmax=3、Hi=2，标准允许但少见）按比例取最近的样本列与行。
/// 边缘的上下文样本复制分量自己的最后一个有效行列（分量尺寸 ceil(X × Hi / Hmax)），而不是读补齐出来的块。
/// </para>
/// </remarks>
internal sealed class JpegUpsampler
{
    /// <summary>三角插值要求分量至少有这么多列（更窄时退化成复制）。</summary>
    private const int MinFancyWidth = 3;

    private readonly JpegComponent _component;
    private readonly byte[] _plane;
    private readonly int _stride;
    private readonly Mode _mode;
    private readonly int _maxVertical;
    private readonly byte[]? _buffer;
    private readonly int[]? _columnMap;

    /// <summary>
    /// 为一个已经解码完的分量准备上采样。
    /// </summary>
    /// <param name="component">分量（样本平面已经填好）。</param>
    /// <param name="frame">帧（给出图片尺寸与最大采样因子）。</param>
    public JpegUpsampler(JpegComponent component, JpegFrame frame)
    {
        _component = component;
        _plane = component.Plane ?? throw new InvalidOperationException("The component has no sample plane.");
        _stride = component.PlaneStride;
        _maxVertical = frame.MaxVerticalFactor;
        _mode = ChooseMode(component, frame);

        if (_mode != Mode.Direct)
        {
            // 三角插值按输入列成对输出，奇数宽度时多写一列
            _buffer = new byte[frame.Width + 1];
        }

        if (_mode == Mode.Nearest)
        {
            _columnMap = new int[frame.Width];
            for (var x = 0; x < frame.Width; x++)
            {
                _columnMap[x] = (int)((long)x * component.HorizontalFactor / frame.MaxHorizontalFactor);
            }
        }
    }

    private enum Mode
    {
        /// <summary>与图片同分辨率，直接取平面里的行。</summary>
        Direct,

        /// <summary>水平 2 倍三角插值。</summary>
        FancyH2V1,

        /// <summary>水平垂直各 2 倍三角插值。</summary>
        FancyH2V2,

        /// <summary>垂直 2 倍三角插值。</summary>
        FancyH1V2,

        /// <summary>其它倍率：最近样本。</summary>
        Nearest,
    }

    /// <summary>
    /// 图片第 <paramref name="y"/> 行对应的这个分量的样本（至少图片宽度那么长）。
    /// </summary>
    public ReadOnlySpan<byte> GetRow(int y)
    {
        var row = (int)((long)y * _component.VerticalFactor / _maxVertical);

        switch (_mode)
        {
            case Mode.Direct:
                return _plane.AsSpan(row * _stride, _stride);

            case Mode.FancyH2V1:
                FancyHorizontal(PlaneRow(row), _buffer!);
                return _buffer;

            case Mode.FancyH2V2:
                FancyBoth(PlaneRow(row), PlaneRow(Neighbour(row, y)), _buffer!);
                return _buffer;

            case Mode.FancyH1V2:
                FancyVertical(PlaneRow(row), PlaneRow(Neighbour(row, y)), (y & 1) == 0 ? 1 : 2, _buffer!);
                return _buffer;

            default:
                var source = PlaneRow(row);
                var buffer = _buffer!;
                var map = _columnMap!;
                for (var x = 0; x < map.Length; x++)
                {
                    buffer[x] = source[map[x]];
                }

                return buffer;
        }
    }

    private static Mode ChooseMode(JpegComponent component, JpegFrame frame)
    {
        var maxH = frame.MaxHorizontalFactor;
        var maxV = frame.MaxVerticalFactor;
        if (maxH % component.HorizontalFactor != 0 || maxV % component.VerticalFactor != 0)
        {
            return Mode.Nearest;
        }

        var ratioH = maxH / component.HorizontalFactor;
        var ratioV = maxV / component.VerticalFactor;
        return (ratioH, ratioV) switch
        {
            (1, 1) => Mode.Direct,
            (2, 1) when component.Width >= MinFancyWidth => Mode.FancyH2V1,
            (2, 2) when component.Width >= MinFancyWidth => Mode.FancyH2V2,
            (1, 2) => Mode.FancyH1V2,
            _ => Mode.Nearest,
        };
    }

    /// <summary>分量第 <paramref name="row"/> 行的有效样本（分量宽度那么长）。</summary>
    private ReadOnlySpan<byte> PlaneRow(int row) => _plane.AsSpan(row * _stride, _component.Width);

    /// <summary>
    /// 垂直 2 倍时的次近行：输出行在一对里靠上就取上一行，靠下就取下一行，到边缘时复制本行。
    /// </summary>
    private int Neighbour(int row, int y)
    {
        var neighbour = (y & 1) == 0 ? row - 1 : row + 1;
        return Math.Clamp(neighbour, 0, _component.Height - 1);
    }

    /// <summary>
    /// 水平 2 倍：输出 2i 取 3/4 的 in[i] 加 1/4 的 in[i-1]，2i+1 取 3/4 的 in[i] 加 1/4 的 in[i+1]；
    /// 两端的外侧样本直接等于端点。
    /// </summary>
    private static void FancyHorizontal(ReadOnlySpan<byte> input, Span<byte> output)
    {
        var last = input.Length - 1;
        output[0] = input[0];
        output[1] = (byte)(((input[0] * 3) + input[1] + 2) >> 2);

        for (var i = 1; i < last; i++)
        {
            var near = input[i] * 3;
            output[2 * i] = (byte)((near + input[i - 1] + 1) >> 2);
            output[(2 * i) + 1] = (byte)((near + input[i + 1] + 2) >> 2);
        }

        output[2 * last] = (byte)(((input[last] * 3) + input[last - 1] + 1) >> 2);
        output[(2 * last) + 1] = input[last];
    }

    /// <summary>
    /// 水平垂直各 2 倍：先在垂直方向取「3 × 最近行 + 次近行」，再在水平方向按 3:1 合成，最后除以 16。
    /// </summary>
    private static void FancyBoth(ReadOnlySpan<byte> nearRow, ReadOnlySpan<byte> farRow, Span<byte> output)
    {
        var last = nearRow.Length - 1;
        var current = (nearRow[0] * 3) + farRow[0];
        var next = (nearRow[1] * 3) + farRow[1];
        output[0] = (byte)(((current * 4) + 8) >> 4);
        output[1] = (byte)(((current * 3) + next + 7) >> 4);

        for (var i = 1; i < last; i++)
        {
            var previous = current;
            current = next;
            next = (nearRow[i + 1] * 3) + farRow[i + 1];
            output[2 * i] = (byte)(((current * 3) + previous + 8) >> 4);
            output[(2 * i) + 1] = (byte)(((current * 3) + next + 7) >> 4);
        }

        output[2 * last] = (byte)(((next * 3) + current + 8) >> 4);
        output[(2 * last) + 1] = (byte)(((next * 4) + 7) >> 4);
    }

    /// <summary>
    /// 垂直 2 倍：3 × 最近行 + 次近行，除以 4；靠上的输出行偏置 1，靠下的偏置 2。
    /// </summary>
    private static void FancyVertical(ReadOnlySpan<byte> nearRow, ReadOnlySpan<byte> farRow, int bias, Span<byte> output)
    {
        for (var i = 0; i < nearRow.Length; i++)
        {
            output[i] = (byte)(((nearRow[i] * 3) + farRow[i] + bias) >> 2);
        }
    }
}
