using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 扩展格式：VP8X + VP8L、VP8X + ALPH + VP8（有损带 alpha）、动画只取第一帧。
/// </summary>
/// <remarks>
/// 有损码流的解码由另一部分提供；在它合入之前，这里验证容器解析、ALPH 平面（与 libwebp 逐字节一致）、
/// 以及整图解码以「有损尚不支持」结束。<c>lossy-alpha.rgba</c> 是完整的参考输出，供合入后按容差比对。
/// </remarks>
public class WebPExtendedFormatTests
{
    public static TheoryData<string, int, int> AlphaFixtures => new()
    {
        { "lossy-alpha", 1, 0 },
        { "lossy-alpha-raw", 0, 0 },
        { "lossy-alpha-best-filter", 1, 3 },
        { "lossy-alpha-filter1", 0, 1 },
        { "lossy-alpha-filter2", 0, 2 },
        { "lossy-alpha-filter3", 0, 3 },
    };

    [Fact]
    public void ExtendedLossless_IdentifiesFromVp8X_AndDecodes()
    {
        var data = WebPAssets.Read("extended-lossless.webp");

        var layout = WebPContainer.Parse(data);
        layout.IsExtended.ShouldBeTrue();
        layout.Frame.Bitstream.FourCC.ShouldBe(WebPFourCC.Vp8L);

        var info = WebPDecoder.Instance.Identify(data, ImageDecodeOptions.Default);
        info.Format.MimeType.ShouldBe("image/webp");
        (info.Width, info.Height).ShouldBe((96, 64));

        RasterAssert.EqualsReference(WebPDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None), WebPAssets.Read("extended-lossless.rgba"), 96, 64);
    }

    [Theory]
    [MemberData(nameof(AlphaFixtures))]
    public void LossyWithAlpha_ContainerFindsAlphAndVp8_AndAlphaPlaneMatchesLibwebp(string name, int compression, int filter)
    {
        var data = WebPAssets.Read($"{name}.webp");

        var layout = WebPContainer.Parse(data);
        layout.IsExtended.ShouldBeTrue();
        layout.IsAnimated.ShouldBeFalse();
        layout.Frame.Bitstream.FourCC.ShouldBe(WebPFourCC.Vp8);
        layout.Frame.Alpha.ShouldNotBeNull();

        var alphaChunk = layout.Frame.Alpha.Value.Slice(data);
        (alphaChunk[0] & 3).ShouldBe(compression);
        ((alphaChunk[0] >> 2) & 3).ShouldBe(filter);

        var (width, height) = Vp8Decoder.ReadSize(layout.Frame.Bitstream.Slice(data));
        (width, height).ShouldBe((96, 64));
        WebPDecoder.Instance.Identify(data, ImageDecodeOptions.Default).Width.ShouldBe(96);

        var alpha = WebPAlphaDecoder.Decode(alphaChunk, width, height, CancellationToken.None);
        alpha.ShouldBe(WebPAssets.Read($"{name}.alpha"));
    }

    [Fact]
    public void LossyWithAlpha_MatchesLibwebpExactly()
    {
        // VP8 部分与 libwebp 的默认解码逐字节相同，ALPH 是无损数据：整张 RGBA 都应逐字节相等。
        var data = WebPAssets.Read("lossy-alpha.webp");

        var image = WebPDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None);
        var info = WebPDecoder.Instance.Identify(data, ImageDecodeOptions.Default);

        RasterAssert.EqualsReference(image, WebPAssets.Read("lossy-alpha.rgba"), info.Width, info.Height);
    }

    [Fact]
    public void ApplyAlpha_ReplacesOnlyTheAlphaChannel()
    {
        var image = new RasterImage(2, 1, new Rgba32(10, 20, 30));
        WebPDecoder.ApplyAlpha(image, [0, 128]);

        image[0, 0].ShouldBe(new Rgba32(10, 20, 30, 0));
        image[1, 0].ShouldBe(new Rgba32(10, 20, 30, 128));
        Should.Throw<InvalidImageContentException>(() => WebPDecoder.ApplyAlpha(image, [1]));
    }

    [Fact]
    public void Animated_DecodesTheFirstFrameAtItsOffsetOnATransparentCanvas()
    {
        var data = WebPAssets.Read("animated.webp");

        var layout = WebPContainer.Parse(data);
        layout.IsAnimated.ShouldBeTrue();
        (layout.Frame.X, layout.Frame.Y, layout.Frame.Width, layout.Frame.Height).ShouldBe((10, 6, 40, 30));

        var info = WebPDecoder.Instance.Identify(data, ImageDecodeOptions.Default);
        (info.Width, info.Height).ShouldBe((64, 48));

        var image = WebPDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None);
        RasterAssert.EqualsReference(image, WebPAssets.Read("animated.rgba"), 64, 48);
        image[0, 0].ShouldBe(Rgba32.Transparent);
        image[63, 47].ShouldBe(Rgba32.Transparent, "the second (opaque blue, full-canvas) frame is not drawn");
    }
}
