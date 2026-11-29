using Tnzi.Imaging.Raster.Codecs.Jpeg;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// JPEG 解码器的变异模糊测试：基线、渐进（含逐次逼近与重启）、CMYK / YCCK、带 Exif 的样本各跑一批随机变异，
/// 合计 9000 次，外加每个样本的逐位置截断。
/// </summary>
/// <remarks>
/// 变异会打到段长度、表的计数、帧尺寸、采样因子、扫描参数、熵编码数据与 Exif 的偏移；
/// 断言解码器只以格式异常或像素上限异常结束，且每次在时限之内（见 <see cref="DecoderFuzz"/>）。
/// </remarks>
public class JpegDecoderFuzzTests
{
    private const int IterationsPerSample = 1500;

    [Theory]
    [InlineData("baseline-420.jpg", 101)]
    [InlineData("progressive-approx.jpg", 202)]
    [InlineData("progressive-restart.jpg", 303)]
    [InlineData("restart-rows.jpg", 404)]
    [InlineData("ycck.jpg", 505)]
    [InlineData("orientation-6.jpg", 606)]
    public void MutatedSamples_FailOnlyWithFormatOrLimitExceptions(string sample, int seed)
    {
        DecoderFuzz.Run(JpegDecoder.Instance, JpegTestData.Asset(sample), IterationsPerSample, seed);
    }
}
