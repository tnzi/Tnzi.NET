namespace Tnzi.Imaging.Tests;

/// <summary>
/// 多帧输入（动画 GIF / WebP、多页 TIFF）：只取第一帧（页），帧数不再是一个内存乘数。
/// </summary>
/// <remarks>
/// <para>
/// 多帧图的每一帧都是一整张画布。全部解出来时，一张 6000×6000 的画布配一千个 1×1 的子图，
/// 是几十 KB 的上传换上百 GB 的分配，而单帧尺寸完全合规。本包的解码器只取第一帧，
/// 于是这类输入的代价就是一张画布，像素上限也只需要判这一张。
/// </para>
/// <para>
/// 遮挡编辑的产物与调用方看到并框选的那一帧一致：动画后面各帧里同一块内容可能挪了位置，
/// 而保留其余帧原样输出，等于把被遮的内容从第二帧起重新播放出来。
/// </para>
/// </remarks>
public class MultiFrameInputTests
{
    [Theory]
    [InlineData("anim4.gif")]
    [InlineData("anim4.webp")]
    [InlineData("pages4.tiff")]
    public void Decode_ReturnsTheFirstFrameOnly(string fileName)
    {
        var image = ImageDecodeGuard.Load(MultiFrameSamples.FourFrames(fileName));

        image.Width.ShouldBe(40);
        image.Height.ShouldBe(40);
        image[20, 20].ShouldBe(MultiFrameSamples.FrameColor(0));
    }

    [Theory]
    [InlineData("anim4.gif")]
    [InlineData("anim4.webp")]
    [InlineData("pages4.tiff")]
    public void TheLimitIsJudgedOnOneFrame_NotOnTheFrameCount(string fileName)
    {
        var bytes = MultiFrameSamples.FourFrames(fileName);

        // 一帧 1600 像素：上限 1600 放行（四帧合计 6400 也不该被算进去），1599 拒绝。
        Should.NotThrow(() => ImageDecodeGuard.Load(bytes, maxPixels: 1600));
        Should.Throw<ImageDecodeLimitExceededException>(() => ImageDecodeGuard.Load(bytes, maxPixels: 1599));
    }

    [Fact]
    public async Task ATinyGifDeclaringAThousandFrames_CostsOneCanvas()
    {
        // 1000 个 1×1 的子图挂在 600×600 的画布上：只解第一帧时就是一张画布的代价。
        var bomb = MultiFrameSamples.GifWithTinyFrames(600, 600, frames: 1000);

        var image = await ImageDecodeGuard.LoadAsync(bomb, maxPixels: 600 * 600);

        image.Width.ShouldBe(600);
        image.Height.ShouldBe(600);
    }

    [Fact]
    public async Task ATinyGifDeclaringAHugeCanvas_IsRejectedBeforeDecoding()
    {
        var bomb = MultiFrameSamples.GifWithTinyFrames(6000, 6000, frames: 1000);

        var ex = await Should.ThrowAsync<ImageDecodeLimitExceededException>(() => ImageDecodeGuard.LoadAsync(bomb, maxPixels: 10_000_000));

        ex.Pixels.ShouldBe(36_000_000);
    }

    [Theory]
    [InlineData("anim4.gif")]
    [InlineData("anim4.webp")]
    public async Task EditAsync_AnAnimatedSource_YieldsARedactedStillOfTheFirstFrame(string fileName)
    {
        var editor = new ImageEditor();

        var result = await editor.EditAsync(MultiFrameSamples.FourFrames(fileName), fileName, new ImageEditRequest
        {
            Redactions = [new NormalizedRect(0, 0, 0.25, 0.25)],
            OutputFormat = ImageOutputFormat.Png
        });

        var output = ImageCodec.Decode(result.Content);
        output[5, 5].ShouldBe(Rgba32.Black);
        output[30, 30].ShouldBe(MultiFrameSamples.FrameColor(0));
    }
}
