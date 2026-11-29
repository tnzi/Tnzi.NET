using Tnzi.Imaging.Raster.Codecs;
using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 变异模糊测试：WebP 解码器对每一份变异的输入都只以允许的方式结束（见 <see cref="DecoderFuzz"/>）。
/// </summary>
public class WebPDecoderFuzzTests
{
    /// <summary>每个样本的随机变异次数：解码器 9 个样本共 13500 次，alpha 3 个样本共 4500 次，外加逐位置截断。</summary>
    private const int IterationsPerFixture = 1500;

    public static TheoryData<string, int> Fixtures => new()
    {
        { "rose-im.webp", 101 },
        { "wizard-im-m6.webp", 102 },
        { "gradient-im.webp", 103 },
        { "gradient-pil-m6.webp", 104 },
        { "palette-2.webp", 105 },
        { "palette-11.webp", 106 },
        { "palette-200.webp", 107 },
        { "extended-lossless.webp", 108 },
        { "animated.webp", 109 },
    };

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Decoder_SurvivesMutations(string fixture, int seed)
    {
        DecoderFuzz.Run(WebPDecoder.Instance, WebPAssets.Read(fixture), IterationsPerFixture, seed);
    }

    [Theory]
    [InlineData("lossy-alpha.webp", 201)]
    [InlineData("lossy-alpha-best-filter.webp", 202)]
    [InlineData("lossy-alpha-filter3.webp", 203)]
    public void AlphaDecoder_SurvivesMutations(string fixture, int seed)
    {
        // 有损码流还解不了，所以直接对 ALPH 块做变异：变异后的字节当作一个 96x64 帧的 alpha 块解码
        var data = WebPAssets.Read(fixture);
        var alpha = WebPContainer.Parse(data).Frame.Alpha!.Value.Slice(data).ToArray();

        DecoderFuzz.Run(new AlphaChunkDecoder(96, 64), alpha, IterationsPerFixture, seed);
    }

    /// <summary>把 ALPH 块的解码包装成 <see cref="IImageDecoder"/>，好交给 <see cref="DecoderFuzz"/>。</summary>
    private sealed class AlphaChunkDecoder(int width, int height) : IImageDecoder
    {
        public ImageFormatInfo Format { get; } = new("WebP-ALPH", "image/webp", ".webp");

        public bool IsMatch(ReadOnlySpan<byte> header) => true;

        public ImageInfo Identify(ReadOnlySpan<byte> data, ImageDecodeOptions options) => new(Format, width, height);

        public RasterImage Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options, CancellationToken cancellationToken)
        {
            var image = new RasterImage(width, height, Rgba32.Black);
            WebPDecoder.ApplyAlpha(image, WebPAlphaDecoder.Decode(data, width, height, cancellationToken));
            return image;
        }
    }
}
