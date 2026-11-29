namespace Tnzi.Imaging.Raster;

/// <summary>
/// 一条矢量路径：若干段已展平的折线。由 <see cref="PathBuilder"/> 构建，构建后不可变。
/// </summary>
/// <remarks>
/// 坐标系与位图一致：原点在左上角，x 向右、y 向下，单位是像素。
/// 填充按<b>非零环绕</b>规则：同向的轮廓叠加仍是内部，反向的轮廓（字形里的洞）抵消。
/// </remarks>
[ExperimentalApi(Reason = "Vector drawing covers what the framework draws today (paths, solid and linear brushes); its surface may still change")]
public sealed class VectorPath
{
    private readonly PathFigure[] _figures;

    internal VectorPath(PathFigure[] figures)
    {
        _figures = Check.NotNull(figures);
        Bounds = ComputeBounds(figures);
    }

    /// <summary>不含任何折线的空路径。</summary>
    public static VectorPath Empty { get; } = new([]);

    /// <summary>折线。</summary>
    public IReadOnlyList<PathFigure> Figures => _figures;

    /// <summary>外接矩形；空路径为 <see cref="RectangleF.Empty"/>。</summary>
    public RectangleF Bounds { get; }

    /// <summary>
    /// 平移，返回新路径。
    /// </summary>
    /// <param name="dx">x 方向位移。</param>
    /// <param name="dy">y 方向位移。</param>
    public VectorPath Translate(float dx, float dy) => Transform(Matrix3x2.CreateTranslation(dx, dy));

    /// <summary>
    /// 对每个顶点施加仿射变换，返回新路径。
    /// </summary>
    /// <param name="matrix">变换矩阵。</param>
    public VectorPath Transform(Matrix3x2 matrix)
    {
        var transformed = new PathFigure[_figures.Length];
        for (var i = 0; i < _figures.Length; i++)
        {
            transformed[i] = _figures[i].Transform(matrix);
        }

        return new VectorPath(transformed);
    }

    /// <summary>
    /// 与另一条路径合并成一条（折线并列，不做布尔运算）。
    /// </summary>
    /// <param name="other">另一条路径。</param>
    public VectorPath Append(VectorPath other)
    {
        Check.NotNull(other);
        return new VectorPath([.. _figures, .. other._figures]);
    }

    private static RectangleF ComputeBounds(PathFigure[] figures)
    {
        var min = new Vector2(float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity);

        foreach (var figure in figures)
        {
            foreach (var point in figure.Points)
            {
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
        }

        return float.IsPositiveInfinity(min.X)
            ? RectangleF.Empty
            : RectangleF.FromLTRB(min.X, min.Y, max.X, max.Y);
    }
}
