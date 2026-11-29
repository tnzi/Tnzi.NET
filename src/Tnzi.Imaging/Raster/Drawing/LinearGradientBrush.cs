namespace Tnzi.Imaging.Raster;

/// <summary>
/// 线性渐变画刷：颜色沿起点到终点的轴线从起始色过渡到结束色，轴线两端之外保持端点颜色。
/// </summary>
/// <remarks>
/// <para>
/// 像素中心 p 投影到轴线上得到 t = (p - 起点)·(终点 - 起点) / |终点 - 起点|²，夹到 [0, 1]；
/// 颜色 = 起始色 + (结束色 - 起始色)·t，在非预乘的 8 位 sRGB 上逐通道（含 alpha）线性插值、四舍五入。
/// 这与大多数 2D 库（Canvas 2D、System.Drawing、ImageSharp）的默认行为一致。
/// </para>
/// <para>
/// 起点与终点重合时没有轴线方向，整片涂结束色（SVG 1.1 第 13.2.2 节对零长度渐变向量的规定）。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "Vector drawing covers what the framework draws today (paths, solid and linear brushes); its surface may still change")]
public sealed class LinearGradientBrush : Brush
{
    private readonly double _axisX;
    private readonly double _axisY;
    private readonly double _inverseLengthSquared;

    /// <summary>
    /// 新建一个线性渐变画刷。
    /// </summary>
    /// <param name="start">轴线起点（图像坐标）。</param>
    /// <param name="end">轴线终点（图像坐标）。</param>
    /// <param name="startColor">起点及其之前的颜色。</param>
    /// <param name="endColor">终点及其之后的颜色。</param>
    public LinearGradientBrush(PointF start, PointF end, Rgba32 startColor, Rgba32 endColor)
    {
        EnsureFinite(start, nameof(start));
        EnsureFinite(end, nameof(end));

        Start = start;
        End = end;
        StartColor = startColor;
        EndColor = endColor;

        _axisX = (double)end.X - start.X;
        _axisY = (double)end.Y - start.Y;
        var lengthSquared = (_axisX * _axisX) + (_axisY * _axisY);
        _inverseLengthSquared = lengthSquared > 0d && double.IsFinite(lengthSquared) ? 1d / lengthSquared : 0d;
    }

    /// <summary>轴线起点。</summary>
    public PointF Start { get; }

    /// <summary>轴线终点。</summary>
    public PointF End { get; }

    /// <summary>起始色。</summary>
    public Rgba32 StartColor { get; }

    /// <summary>结束色。</summary>
    public Rgba32 EndColor { get; }

    internal override void GetColors(int x, int y, Span<Rgba32> colors)
    {
        if (_inverseLengthSquared == 0d)
        {
            colors.Fill(EndColor);
            return;
        }

        var dy = y + 0.5d - Start.Y;
        for (var i = 0; i < colors.Length; i++)
        {
            var dx = x + i + 0.5d - Start.X;
            var t = Math.Clamp(((dx * _axisX) + (dy * _axisY)) * _inverseLengthSquared, 0d, 1d);
            colors[i] = new Rgba32(
                Interpolate(StartColor.R, EndColor.R, t),
                Interpolate(StartColor.G, EndColor.G, t),
                Interpolate(StartColor.B, EndColor.B, t),
                Interpolate(StartColor.A, EndColor.A, t));
        }
    }

    private static byte Interpolate(byte from, byte to, double t) => (byte)(from + ((to - from) * t) + 0.5d);

    private static void EnsureFinite(PointF point, string name)
    {
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
        {
            throw new ArgumentException($"Gradient points must be finite numbers; got ({point.X}, {point.Y}).", name);
        }
    }
}
