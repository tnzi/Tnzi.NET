namespace Tnzi.Imaging.Raster;

/// <summary>
/// 缩放时的重采样滤波器。
/// </summary>
/// <remarks>零值是 <see cref="Bicubic"/>：未赋值的字段与 <c>default</c> 都落在照片缩放的默认选择上。</remarks>
public enum ResamplingFilter
{
    /// <summary>
    /// 双三次（Catmull-Rom 样条，B = 0、C = 0.5）：照片缩放的默认选择。
    /// </summary>
    /// <remarks>
    /// 缩小时核的支撑范围按缩小倍数放大，每个输出像素覆盖它对应的整块源像素（真正的抗锯齿缩小），
    /// 而不是只看中心附近的 4×4 个点；那样缩小细纹理会出摩尔纹、缩小细线会断。
    /// </remarks>
    Bicubic = 0,

    /// <summary>
    /// 最近邻：每个输出像素取离它中心最近的那个源像素，不做任何混合。
    /// </summary>
    /// <remarks>
    /// 整数倍放大时是精确的像素复制（3 倍放大后每个源像素恰好变成 3×3 的同色块），
    /// 放大二维码这类硬边图案用它：插值会在模块边缘造出灰色过渡，反而让读码更难。
    /// </remarks>
    NearestNeighbor = 1
}
