namespace Tnzi.Imaging.Raster;

/// <summary>
/// 光栅化器里的一条边：已经裁到裁剪框内、换成裁剪框局部坐标的有向线段（保留原方向，环绕数的正负由它决定）。
/// </summary>
/// <param name="X0">起点 x。</param>
/// <param name="Y0">起点 y。</param>
/// <param name="X1">终点 x。</param>
/// <param name="Y1">终点 y（与 <paramref name="Y0"/> 不相等：水平边不贡献覆盖率，不收）。</param>
internal readonly record struct CoverageEdge(double X0, double Y0, double X1, double Y1)
{
    /// <summary>上端 y。</summary>
    public double Top => Math.Min(Y0, Y1);

    /// <summary>下端 y。</summary>
    public double Bottom => Math.Max(Y0, Y1);
}
