using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 有损 WebP（VP8 关键帧）与 libwebp 默认解码的逐像素比对。
/// </summary>
/// <remarks>
/// <para>
/// 样本都由 libwebp 1.3.2 编码：直接调用它的高级编码 API（可以设定分区数等全部参数）、经 ImageMagick 与经 Pillow，
/// 见 <c>Assets/lossy/generate.sh</c>；
/// 参考输出是 ImageMagick 经 libwebp 默认配置解出的 RGBA（Pillow 解出的与之逐字节相同）。
/// 覆盖：1×1、17×13、100×7 这类不是 16 倍数的尺寸（解整宏块再裁）、简单 / 普通 / 关闭三种环路滤波、
/// 锐度、1 段与 4 段、2 / 4 / 8 个 DCT 分区、跳过系数的宏块、质量 5 到 100、method 0 到 6、照片与平面图形，
/// 以及 VP8X 扩展格式（带 ALPH 与带 EXIF）里的 VP8 块。
/// </para>
/// <para>
/// 比对是逐字节相等：VP8 的重建在规范里是逐位精确的，上采样与 YUV 转 RGB 照 libwebp 的整数步骤实现，
/// 所以没有容差可言。alpha 在比对前换成 255：VP8 块只有颜色，alpha 由容器叠加。
/// </para>
/// </remarks>
public class Vp8DecoderConformanceTests
{
    public static TheoryData<string, int, int> Fixtures => new()
    {
        { "one-1x1", 1, 1 },
        { "odd-17x13", 17, 13 },
        { "wide-100x7", 100, 7 },
        { "photo-q90-strong-filter", 96, 64 },
        { "photo-q75-simple-filter", 96, 64 },
        { "photo-q75-no-filter", 96, 64 },
        { "photo-q60-sharpness7", 96, 64 },
        { "photo-q50-sharpness3", 96, 64 },
        { "photo-q5", 96, 64 },
        { "photo-q100", 96, 64 },
        { "photo-method0", 96, 64 },
        { "photo-method6-segments1", 96, 64 },
        { "photo-segments4-sns100", 96, 64 },
        { "photo-sns0-autofilter", 96, 64 },
        { "rose-q85", 70, 46 },
        { "flat-q80", 96, 64 },
        { "flat-q30-simple", 96, 64 },
        { "blocks-q40-skip", 112, 80 },
        { "tall-partitions8", 64, 128 },
        { "tall-partitions4-simple", 64, 128 },
        { "tall-partitions2", 64, 128 },
        { "rose-imagemagick-default", 70, 46 },
        { "alpha-vp8x", 48, 48 },
        { "pillow-q40-method4", 96, 64 },
        { "pillow-q95-method1", 96, 64 },
        { "pillow-rose-q70-method6", 70, 46 },
        { "pillow-flat-exif-vp8x", 96, 64 },
    };

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Decode_MatchesLibwebpExactly(string name, int width, int height)
    {
        var image = Vp8Decoder.Decode(Vp8TestFiles.ReadPayload(name), ImageDecodeOptions.Default, CancellationToken.None);

        RasterAssert.EqualsReference(image, Vp8TestFiles.ReadOpaqueReference(name), width, height);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void ReadSize_ReturnsTheFrameSize(string name, int width, int height)
    {
        Vp8Decoder.ReadSize(Vp8TestFiles.ReadPayload(name)).ShouldBe((width, height));
    }
}
