using System.Diagnostics;
using Tnzi.Imaging.Raster.Codecs.Gif;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// GIF 解码器对恶意与损坏输入的回归测试。
/// </summary>
public class GifDecoderRobustnessTests
{
    private static readonly byte[] FourColors = GifTestFiles.Table((255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255));

    private static readonly Rgba32 Red = new(255, 0, 0), Green = new(0, 255, 0), Blue = new(0, 0, 255), White = new(255, 255, 255);

    private static RasterImage Decode(byte[] file) => GifDecoder.Instance.Decode(file, ImageDecodeOptions.Default, CancellationToken.None);

    private static byte[] Gif(params byte[][] parts) => [.. parts.SelectMany(p => p), 0x3B];

    private static byte[] Indices(int count, Func<int, int> index) => [.. Enumerable.Range(0, count).Select(i => (byte)index(i))];

    [Fact]
    public void TinyFileDeclaringAHugeScreen_IsRejectedBeforeAllocating()
    {
        var file = Gif(GifTestFiles.Header(65535, 65535, FourColors), GifTestFiles.Image(0, 0, 1, 1, 2, GifTestFiles.LiteralLzw([0], 2)));

        GifDecoder.Instance.Identify(file, ImageDecodeOptions.Default).Pixels.ShouldBe(65535L * 65535);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(file));
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(100_000);
    }

    [Fact]
    public void HugeFrameOnATinyScreen_GrowsTheCanvasPastTheLimit_AndIsRejectedBeforeAllocating()
    {
        // 帧总在（扩大后的）画布之内，所以画布的上限检查同时管住了 LZW 的解码工作量
        var file = Gif(GifTestFiles.Header(1, 1, FourColors), GifTestFiles.Image(0, 0, 65535, 65535, 2, GifTestFiles.LiteralLzw([0], 2)));

        GifDecoder.Instance.Identify(file, ImageDecodeOptions.Default).Pixels.ShouldBe(65535L * 65535);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(file));
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(100_000);
    }

    [Fact]
    public void LzwStreamWithoutClearOrEndCode_DecodesUntilTheDataRunsOut()
    {
        // 200×200 的帧，数据是 20 KB 的零：一直是字面码 0，码表写满后停在 12 位，既没有清除码也没有结束码
        var file = Gif(GifTestFiles.Header(200, 200, FourColors), GifTestFiles.Image(0, 0, 200, 200, 2, new byte[20_000]));

        var watch = Stopwatch.StartNew();
        var image = Decode(file);

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
        var pixels = image.GetPixelSpan().ToArray();
        var decoded = pixels.Count(p => p == Red);
        decoded.ShouldBeGreaterThan(10_000);
        decoded.ShouldBeLessThan(200 * 200);
        pixels.Skip(decoded).ShouldAllBe(p => p == Rgba32.Transparent);
    }

    [Fact]
    public void LiteralStreamWithoutClearOrEndCode_DecodesEveryPixel()
    {
        var indices = Indices(5 * 4, i => i % 4);
        var file = Gif(GifTestFiles.Header(5, 4, FourColors), GifTestFiles.Image(0, 0, 5, 4, 2, GifTestFiles.LiteralLzw(indices, 2, clear: false, end: false)));

        var image = Decode(file);

        image[0, 0].ShouldBe(Red);
        image[4, 3].ShouldBe(White);
    }

    [Theory]
    [InlineData(60_000, 0)]
    [InlineData(0, 60_000)]
    [InlineData(3, 2)]
    public void FramePositionedOutsideTheScreen_GrowsTheCanvas_AsBrowsersShowIt(int left, int top)
    {
        // 屏幕 4×3，帧 3×3：Chromium、Pillow、ImageMagick 都把画布扩大到 max(屏幕, 帧的右 / 下边界)
        var file = Gif(GifTestFiles.Header(4, 3, FourColors), GifTestFiles.Image(left, top, 3, 3, 2, GifTestFiles.LiteralLzw(Indices(9, _ => 1), 2)));

        var info = GifDecoder.Instance.Identify(file, ImageDecodeOptions.Default);
        var image = Decode(file);

        (image.Width, image.Height).ShouldBe((Math.Max(4, left + 3), Math.Max(3, top + 3)));
        (info.Width, info.Height).ShouldBe((image.Width, image.Height));
        image.GetPixelSpan().ToArray().Count(p => p == Green).ShouldBe(9);
        image[left + 2, top + 2].ShouldBe(Green);
        image[0, 0].ShouldBe(left == 0 && top == 0 ? Green : Rgba32.Transparent);
    }

    [Fact]
    public void FramePushingTheGrownCanvasOverTheLimit_IsRejectedBeforeAllocating()
    {
        // 1×1 的屏幕、位于 (60000, 60000) 的 1×1 帧：画布要扩到 60001×60001，像素上限照样生效
        var file = Gif(GifTestFiles.Header(1, 1, FourColors), GifTestFiles.Image(60_000, 60_000, 1, 1, 2, GifTestFiles.LiteralLzw([1], 2)));

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(file));
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(100_000);
    }

    [Fact]
    public void FrameOverlappingTheRightEdge_DoesNotWrapIntoTheNextRow()
    {
        var file = Gif(GifTestFiles.Header(4, 2, FourColors), GifTestFiles.Image(2, 0, 4, 2, 2, GifTestFiles.LiteralLzw(Indices(8, i => i % 4), 2)));

        var image = Decode(file);

        image.Width.ShouldBe(6);
        image[2, 0].ShouldBe(Red);
        image[5, 0].ShouldBe(White);
        image[0, 1].ShouldBe(Rgba32.Transparent);
        image[2, 1].ShouldBe(Red);
    }

    [Fact]
    public void IndexPastTheColorTable_IsOpaqueBlack_AsChromiumShowsIt()
    {
        // 两项的颜色表，索引 0-3
        var file = Gif(GifTestFiles.Header(4, 1, GifTestFiles.Table((255, 0, 0), (0, 255, 0))), GifTestFiles.Image(0, 0, 4, 1, 2, GifTestFiles.LiteralLzw(Indices(4, i => i), 2)));

        Decode(file).GetPixelSpan().ToArray().ShouldBe([Red, Green, Rgba32.Black, Rgba32.Black]);
    }

    [Fact]
    public void ImageWithoutAnyColorTable_IsOpaqueBlack_ExceptTheTransparentIndex()
    {
        var file = Gif(GifTestFiles.Header(4, 1), GifTestFiles.GraphicControl(2), GifTestFiles.Image(0, 0, 4, 1, 2, GifTestFiles.LiteralLzw(Indices(4, i => i), 2)));

        Decode(file).GetPixelSpan().ToArray().ShouldBe([Rgba32.Black, Rgba32.Black, Rgba32.Transparent, Rgba32.Black]);
    }

    [Fact]
    public void CodeBeyondTheTable_StopsDecoding()
    {
        // 清除码 4、字面 1、然后码 7（下一个待分配的是 6）：数据不可信，就此停下
        var writer = new GifBitWriter();
        writer.Write(4, 3);
        writer.Write(1, 3);
        writer.Write(7, 3);
        writer.Write(2, 3);
        var image = Decode(Gif(GifTestFiles.Header(3, 1, FourColors), GifTestFiles.Image(0, 0, 3, 1, 2, writer.ToArray())));

        image[0, 0].ShouldBe(Green);
        image[1, 0].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void KwKwKCode_ExpandsToThePreviousStringPlusItsFirstIndex()
    {
        // 清除、字面 1、码 6（= 下一个待分配：1 1）、结束：解出 1 1 1
        var writer = new GifBitWriter();
        writer.Write(4, 3);
        writer.Write(1, 3);
        writer.Write(6, 3);
        writer.Write(5, 3);
        var image = Decode(Gif(GifTestFiles.Header(3, 1, FourColors), GifTestFiles.Image(0, 0, 3, 1, 2, writer.ToArray())));

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Green);
    }

    [Fact]
    public void ImageDataCutOff_LeavesTheRestTransparent()
    {
        var lzw = GifTestFiles.LiteralLzw(Indices(64, i => 2), 2);
        var file = Gif(GifTestFiles.Header(8, 8, FourColors), GifTestFiles.Image(0, 0, 8, 8, 2, lzw));
        var cut = file[..(file.Length - 1 - (lzw.Length / 2))];

        var image = Decode(cut);

        image[0, 0].ShouldBe(Blue);
        image[7, 7].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void TransparencyIndex_AppliesOnlyWhenItsFlagIsSet()
    {
        var indices = Indices(4, i => i);
        var withFlag = Gif(GifTestFiles.Header(4, 1, FourColors), GifTestFiles.GraphicControl(2), GifTestFiles.Image(0, 0, 4, 1, 2, GifTestFiles.LiteralLzw(indices, 2)));
        var withoutFlag = Gif(GifTestFiles.Header(4, 1, FourColors), GifTestFiles.GraphicControl(null), GifTestFiles.Image(0, 0, 4, 1, 2, GifTestFiles.LiteralLzw(indices, 2)));

        Decode(withFlag)[2, 0].ShouldBe(Rgba32.Transparent);
        Decode(withoutFlag)[2, 0].ShouldBe(Blue);
    }

    [Fact]
    public void PlainTextExtension_DoesNotCancelThePrecedingGraphicControl_AsBrowsersShowIt()
    {
        // 规范说纯文本扩展消耗它前面的图形控制扩展；浏览器不渲染纯文本，透明索引照样作用于图像
        byte[] plainText = [0x21, 0x01, 12, 0, 0, 0, 0, 8, 0, 8, 0, 8, 8, 1, 0, 2, (byte)'h', (byte)'i', 0];
        var file = Gif(GifTestFiles.Header(4, 1, FourColors), GifTestFiles.GraphicControl(2), plainText, GifTestFiles.Image(0, 0, 4, 1, 2, GifTestFiles.LiteralLzw(Indices(4, i => i), 2)));

        Decode(file)[2, 0].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void ZeroSizedFrame_GivesATransparentCanvas()
    {
        var file = Gif(GifTestFiles.Header(3, 2, FourColors), GifTestFiles.Image(0, 0, 0, 5, 2, [0x04]));

        Decode(file).GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.Transparent);
    }

    [Fact]
    public void ZeroScreenAndZeroFrame_IsCorrupt()
    {
        var file = Gif(GifTestFiles.Header(0, 0, FourColors), GifTestFiles.Image(0, 0, 0, 0, 2, [0x04]));

        Should.Throw<InvalidImageContentException>(() => Decode(file));
        Should.Throw<InvalidImageContentException>(() => GifDecoder.Instance.Identify(file, ImageDecodeOptions.Default));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(12)]
    public void IllegalMinimumCodeSize_IsCorrupt(int minCodeSize)
    {
        var file = Gif(GifTestFiles.Header(2, 2, FourColors), GifTestFiles.Image(0, 0, 2, 2, minCodeSize, [0, 0]));

        Should.Throw<InvalidImageContentException>(() => Decode(file)).Message.ShouldContain("minimum code size");
    }

    [Fact]
    public void FileWithOnlyATrailer_HasNoImage()
    {
        Should.Throw<InvalidImageContentException>(() => Decode(Gif(GifTestFiles.Header(2, 2, FourColors)))).Message.ShouldContain("no image");
    }

    [Fact]
    public void UnknownBlock_IsCorrupt()
    {
        Should.Throw<InvalidImageContentException>(() => Decode(Gif(GifTestFiles.Header(2, 2, FourColors), [0x99])));
    }

    [Fact]
    public void ExtensionSubBlockRunningPastTheEnd_IsCorrupt()
    {
        byte[] file = [.. GifTestFiles.Header(2, 2, FourColors), 0x21, 0xFE, 200, 1, 2, 3];

        Should.Throw<InvalidImageContentException>(() => Decode(file));
    }

    [Fact]
    public void ColorTableRunningPastTheEnd_IsCorrupt()
    {
        var header = GifTestFiles.Header(2, 2, FourColors);
        header[10] = 0x87; // 声明 256 项的全局表，实际只有 4 项

        Should.Throw<InvalidImageContentException>(() => Decode(header));
    }

    [Fact]
    public void TruncatedHeaders_AreCorrupt()
    {
        var file = Gif(GifTestFiles.Header(2, 2, FourColors), GifTestFiles.Image(0, 0, 2, 2, 2, GifTestFiles.LiteralLzw([0, 1, 2, 3], 2)));

        Should.Throw<InvalidImageContentException>(() => Decode(file[..10]));
        Should.Throw<InvalidImageContentException>(() => Decode(file[..(13 + 12 + 5)]));
    }

    [Fact]
    public void Identify_WithAZeroScreen_UsesTheFrameExtent()
    {
        var file = Gif(GifTestFiles.Header(0, 7, FourColors), GifTestFiles.Image(3, 0, 5, 2, 2, GifTestFiles.LiteralLzw(Indices(10, _ => 0), 2)));

        var info = GifDecoder.Instance.Identify(file, ImageDecodeOptions.Default);

        (info.Width, info.Height).ShouldBe((8, 7));
    }

    [Fact]
    public void NotAGif_IsUnknown()
    {
        Should.Throw<UnknownImageFormatException>(() => Decode("GIF88a............"u8.ToArray()));
        Should.Throw<UnknownImageFormatException>(() => GifDecoder.Instance.Identify([], ImageDecodeOptions.Default));
    }

    [Fact]
    public void CancelledToken_StopsDecoding()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var file = Gif(GifTestFiles.Header(2, 2, FourColors), GifTestFiles.Image(0, 0, 2, 2, 2, GifTestFiles.LiteralLzw([0, 1, 2, 3], 2)));

        Should.Throw<OperationCanceledException>(() => GifDecoder.Instance.Decode(file, ImageDecodeOptions.Default, cancelled.Token));
    }
}
