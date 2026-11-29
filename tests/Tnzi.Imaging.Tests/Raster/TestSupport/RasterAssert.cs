namespace Tnzi.Imaging.Tests;

/// <summary>
/// 测试样本的读取，以及解码结果与参考解码器输出的比对。
/// </summary>
/// <remarks>
/// <para>
/// 参考输出是由独立实现（libjpeg-turbo / libpng / libtiff / libwebp，经 ImageMagick 或 Pillow）解出的
/// 原始 RGBA 字节（<c>convert x -depth 8 rgba:x.rgba</c>），与样本一起提交在各格式的 <c>Assets/</c> 目录下。
/// 无损格式要求逐字节相等；有损格式（JPEG、有损 WebP）的 IDCT 与上采样各家实现略有差异，按容差比。
/// </para>
/// </remarks>
internal static class RasterAssert
{
    /// <summary>读一个样本文件（相对于测试输出目录，例如 <c>Raster/Png/Assets/basn2c08.png</c>）。</summary>
    public static byte[] ReadAsset(string relativePath)
    {
        var path = Path.Combine(AppContext.BaseDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(path).ShouldBeTrue($"Test asset {relativePath} is missing from the test output.");
        return File.ReadAllBytes(path);
    }

    /// <summary>
    /// 解码结果与参考 RGBA 字节逐字节相等。
    /// </summary>
    public static void EqualsReference(RasterImage actual, byte[] referenceRgba, int width, int height)
    {
        actual.Width.ShouldBe(width);
        actual.Height.ShouldBe(height);
        referenceRgba.Length.ShouldBe(width * height * 4, "The reference RGBA dump does not match the stated size.");

        var pixels = actual.GetPixelSpan();
        for (var i = 0; i < pixels.Length; i++)
        {
            var expected = new Rgba32(referenceRgba[i * 4], referenceRgba[(i * 4) + 1], referenceRgba[(i * 4) + 2], referenceRgba[(i * 4) + 3]);
            if (pixels[i] != expected)
            {
                throw new Xunit.Sdk.XunitException($"Pixel ({i % width}, {i / width}) is {pixels[i]} but the reference decoder produced {expected}.");
            }
        }
    }

    /// <summary>
    /// 与参考 RGBA 字节在容差内一致：单通道最大误差不超过 <paramref name="maxChannelError"/>，
    /// 且整幅图的 PSNR 不低于 <paramref name="minPsnr"/> dB。
    /// </summary>
    /// <returns>实测的最大单通道误差与 PSNR，供测试写进断言信息或报告。</returns>
    public static (int MaxError, double Psnr) CloseToReference(RasterImage actual, byte[] referenceRgba, int width, int height, int maxChannelError, double minPsnr)
    {
        actual.Width.ShouldBe(width);
        actual.Height.ShouldBe(height);
        referenceRgba.Length.ShouldBe(width * height * 4, "The reference RGBA dump does not match the stated size.");

        var pixels = actual.GetPixelSpan();
        var maxError = 0;
        double squared = 0;

        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            var offset = i * 4;
            Accumulate(p.R, referenceRgba[offset], ref maxError, ref squared);
            Accumulate(p.G, referenceRgba[offset + 1], ref maxError, ref squared);
            Accumulate(p.B, referenceRgba[offset + 2], ref maxError, ref squared);
            Accumulate(p.A, referenceRgba[offset + 3], ref maxError, ref squared);
        }

        var mse = squared / (pixels.Length * 4.0);
        var psnr = mse == 0 ? double.PositiveInfinity : 10 * Math.Log10(255.0 * 255.0 / mse);

        maxError.ShouldBeLessThanOrEqualTo(maxChannelError, $"Largest channel difference from the reference decoder (PSNR {psnr:F1} dB).");
        psnr.ShouldBeGreaterThanOrEqualTo(minPsnr, $"PSNR against the reference decoder (largest channel difference {maxError}).");

        return (maxError, psnr);
    }

    private static void Accumulate(byte actual, byte expected, ref int maxError, ref double squared)
    {
        var diff = Math.Abs(actual - expected);
        maxError = Math.Max(maxError, diff);
        squared += diff * diff;
    }
}
