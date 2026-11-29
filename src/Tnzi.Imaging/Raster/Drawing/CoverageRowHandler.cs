namespace Tnzi.Imaging.Raster;

/// <summary>
/// 收一行覆盖率：第 <paramref name="y"/> 行从第 <paramref name="x"/> 列起的连续像素，
/// 每个像素被形状覆盖的比例（0..1，抗锯齿边缘上是小数）。
/// </summary>
/// <param name="y">行（图像坐标）。</param>
/// <param name="x">第一个像素的列（图像坐标）。</param>
/// <param name="coverage">覆盖率；只在回调期间有效，回调返回后缓冲区会被复用。</param>
internal delegate void CoverageRowHandler(int y, int x, ReadOnlySpan<float> coverage);
