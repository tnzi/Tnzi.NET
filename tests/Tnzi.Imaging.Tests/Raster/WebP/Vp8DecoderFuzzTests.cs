namespace Tnzi.Imaging.Tests;

/// <summary>
/// VP8 解码器的变异模糊测试：每一份变异都只能解出一张图、或者以允许的格式异常 / 上限异常结束。
/// </summary>
/// <remarks>
/// 经 <see cref="Vp8FuzzDecoder"/> 直接调用 VP8 解码器（不经 <c>ImageCodec</c> 的兜底），
/// 样本覆盖单宏块、裁切、跳过系数、8 个分区、简单滤波、低质量与 VP8X 容器；
/// 合计 7,000 次随机变异，外加每个样本的逐位置截断。
/// </remarks>
public class Vp8DecoderFuzzTests
{
    private const int IterationsPerFixture = 1_000;

    [Theory]
    [InlineData("one-1x1", 101)]
    [InlineData("odd-17x13", 102)]
    [InlineData("blocks-q40-skip", 103)]
    [InlineData("tall-partitions8", 104)]
    [InlineData("photo-q5", 105)]
    [InlineData("flat-q30-simple", 106)]
    [InlineData("alpha-vp8x", 107)]
    public void MutatedFiles_FailOnlyInAllowedWays(string name, int seed)
    {
        DecoderFuzz.Run(new Vp8FuzzDecoder(), Vp8TestFiles.ReadFile(name), IterationsPerFixture, seed);
    }
}
