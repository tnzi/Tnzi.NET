namespace Tnzi.Imaging.Tests;

/// <summary>
/// WebP 测试样本的读取（样本由 <c>Assets/generate.py</c> 生成）。
/// </summary>
internal static class WebPAssets
{
    /// <summary>读一个样本文件。</summary>
    public static byte[] Read(string fileName) => RasterAssert.ReadAsset($"Raster/WebP/Assets/{fileName}");
}
