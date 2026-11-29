namespace Tnzi.Imaging.Raster;

/// <summary>
/// 路径里的一段连续折线（曲线在构建时已经按容差展平成折线）。
/// </summary>
/// <remarks>
/// 填充时开放的折线按首尾相连处理；描边时只有 <see cref="IsClosed"/> 为真的才画回起点的那一段。
/// </remarks>
[ExperimentalApi(Reason = "Vector drawing covers what the framework draws today (paths, solid and linear brushes); its surface may still change")]
public sealed class PathFigure
{
    private readonly Vector2[] _points;

    internal PathFigure(Vector2[] points, bool isClosed)
    {
        _points = Check.NotNull(points);
        IsClosed = isClosed;
    }

    /// <summary>折线的顶点（至少两个）。</summary>
    public ReadOnlySpan<Vector2> Points => _points;

    /// <summary>是否闭合（最后一个顶点连回第一个）。</summary>
    public bool IsClosed { get; }

    /// <summary>
    /// 对每个顶点施加仿射变换，返回新的折线。
    /// </summary>
    /// <param name="matrix">变换矩阵。</param>
    public PathFigure Transform(Matrix3x2 matrix)
    {
        var transformed = new Vector2[_points.Length];
        for (var i = 0; i < _points.Length; i++)
        {
            transformed[i] = Vector2.Transform(_points[i], matrix);
        }

        return new PathFigure(transformed, IsClosed);
    }
}
