using Tnzi.Imaging.Raster.Codecs.WebP;
using Xunit.Abstractions;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 无损 WebP 样本（libwebp 经 ImageMagick 与 Pillow 编出）与参考解码器的输出逐字节比对。
/// </summary>
public class WebPLosslessConformanceTests(ITestOutputHelper output)
{
    /// <summary>无损样本（不含扩展名）。</summary>
    internal static readonly string[] FixtureNames =
    [
        "rose-im", "rose-im-m6", "rose-pil-m0", "wizard-im-m6", "wizard-pil-m2", "granite-im", "logo-pil-m4",
        "gradient-im", "gradient-pil-m6", "gradient-pil-m1", "palette-2", "palette-4", "palette-11", "palette-200",
        "tiny-1x1", "tiny-5x1", "extended-lossless",
    ];

    public static TheoryData<string> LosslessFixtures => new(FixtureNames);

    [Theory]
    [MemberData(nameof(LosslessFixtures))]
    public void Decode_MatchesReferenceDecoderExactly(string name)
    {
        var data = WebPAssets.Read($"{name}.webp");
        var reference = WebPAssets.Read($"{name}.rgba");

        var info = WebPDecoder.Instance.Identify(data, ImageDecodeOptions.Default);
        var image = WebPDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None);

        RasterAssert.EqualsReference(image, reference, info.Width, info.Height);
    }

    [Fact]
    public void Fixtures_CoverEveryTransformPackingWidthColorCacheAndMetaPrefixCodes()
    {
        var transforms = new HashSet<Vp8LTransformType>();
        var packingBits = new HashSet<int>();
        var cacheBits = new HashSet<int>();
        var maxGroups = 0;
        long backwardReferences = 0;
        long cacheHits = 0;

        foreach (var name in FixtureNames)
        {
            var data = WebPAssets.Read($"{name}.webp");
            var features = new Vp8LFeatures();
            Vp8LDecoder.Decode(WebPContainer.Parse(data).Frame.Bitstream.Slice(data), ImageDecodeOptions.Default, CancellationToken.None, features);

            output.WriteLine($"{name}: [{string.Join(", ", features.Transforms)}] colors={features.ColorTableSize} cache={features.ColorCacheBits} " +
                             $"groups={features.PrefixCodeGroups} copies={features.BackwardReferences} cacheHits={features.ColorCacheHits}");

            transforms.UnionWith(features.Transforms);
            if (features.ColorTableSize > 0)
            {
                packingBits.Add(Vp8LInverseTransforms.PackingBits(features.ColorTableSize));
            }

            cacheBits.Add(features.ColorCacheBits);
            maxGroups = Math.Max(maxGroups, features.PrefixCodeGroups);
            backwardReferences += features.BackwardReferences;
            cacheHits += features.ColorCacheHits;
        }

        transforms.ShouldBe(Enum.GetValues<Vp8LTransformType>(), ignoreOrder: true);
        packingBits.ShouldBe([0, 1, 2, 3], ignoreOrder: true);
        cacheBits.Count.ShouldBeGreaterThan(2, "fixtures with and without color caches of several sizes");
        maxGroups.ShouldBeGreaterThan(1, "at least one fixture uses an entropy image");
        backwardReferences.ShouldBeGreaterThan(0);
        cacheHits.ShouldBeGreaterThan(0);
    }
}
