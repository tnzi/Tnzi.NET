using ZXing;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// <see cref="QrCodeReader"/> 的行为。
/// </summary>
/// <remarks>
/// <para>
/// 这里的形变不是想象出来的，是纸质回路的常态：整页扫描、几度歪斜、倒着放进扫描仪、
/// 传真那点可怜的采样率。每一条对应一种真实的失效方式。
/// </para>
/// <para>
/// ★ 断言用的图一律是<b>当场生成再劣化</b>的，不放二进制夹具：
/// 夹具会把「当初那一版编码器的输出」冻起来，而这些测试要守的是往返闭合本身。
/// </para>
/// </remarks>
public class QrCodeReaderTests
{
    private const string Payload = "TNZI-CORR-000123";

    private static readonly QrCodeGenerator Generator = new();
    private static readonly QrCodeReader Reader = new();

    private static RasterImage Code(int pixelsPerModule = 10)
    {
        var image = Generator.Generate(new QrCodeRequest
        {
            Payload = Payload,
            ErrorCorrection = QrErrorCorrection.Quartile,
            MinVersion = 1,
            MaxVersion = 1,
            PixelsPerModule = pixelsPerModule
        });

        return ImageCodec.Decode(image.Content);
    }

    /// <summary>
    /// 存成 PNG。编码器只写 8 位 RGB / RGBA，从不按内容挑调色板，灰阶不会在这一步被量化掉。
    /// </summary>
    private static byte[] ToPng(RasterImage image) => ImageCodec.EncodePng(image);

    private static RasterImage Rotate(RasterImage source, float degrees) => PaperChain.Rotate(source, degrees);

    [Fact]
    public async Task ReadAsync_RoundTripsAFreshlyGeneratedCode()
    {
        var code = Code();

        var result = await Reader.ReadAsync(ToPng(code));

        result.Found.ShouldBeTrue();
        result.Payload.ShouldBe(Payload);
    }

    [Fact]
    public async Task ReadAsync_ReadsACodeThatWentInUpsideDown()
    {
        var code = Code();
        var upsideDown = Rotate(code, 180f);

        var result = await Reader.ReadAsync(ToPng(upsideDown));

        result.Payload.ShouldBe(Payload);
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(-2.5f)]
    public async Task ReadAsync_ReadsACodeSkewedByACoupleOfDegrees(float degrees)
    {
        var code = Code();
        var skewed = Rotate(code, degrees);

        var result = await Reader.ReadAsync(ToPng(skewed));

        result.Payload.ShouldBe(Payload);
    }

    [Theory]
    [InlineData(2.39)]
    [InlineData(2.93)]
    [InlineData(3.33)]
    public async Task ReadAsync_ReadsACodeSampledAtTwoOrThreePixelsPerModule(double pixelsPerModule)
    {
        // 走一遍简化的传真链路：印大 -> 歪一点 -> 模糊 -> 按目标采样率缩小 -> 二值化。
        var printed = Code(pixelsPerModule: 12);
        var skewed = Rotate(printed, 1.5f);

        var totalModules = skewed.Width / 12;
        var scanned = (int)Math.Round(totalModules * pixelsPerModule);

        var faxed = PaperChain.Threshold(PaperChain.BoxResize(RasterProcessing.GaussianBlur(skewed, 1.2f), scanned, scanned), 0.5f);

        var result = await Reader.ReadAsync(ToPng(faxed));

        result.Payload.ShouldBe(Payload, $"每模块 {pixelsPerModule} 个扫描像素是传真回传的常态");
    }

    [Fact]
    public async Task ReadAsync_FindsACodeSittingInTheCornerOfAWholePage()
    {
        // 真实输入是一整页，不是裁好的码。
        var code = Code(pixelsPerModule: 8);
        var page = new RasterImage(1700, 2200, Rgba32.White);
        new RasterCanvas(page).DrawImage(code, new Point(1400, 120));

        var result = await Reader.ReadAsync(ToPng(page));

        result.Payload.ShouldBe(Payload);
    }

    [Fact]
    public async Task ReadAsync_OnAPageWithNoCode_ReportsNotFoundInsteadOfThrowing()
    {
        // ★ 一张没有码的纸是正常输入（回错了页、码被折住了），不是故障。
        var blank = new RasterImage(600, 800, Rgba32.White);

        var result = await Reader.ReadAsync(ToPng(blank));

        result.Found.ShouldBeFalse();
        result.Payload.ShouldBeNull();
        result.ShouldBe(QrCodeScanResult.NotFound);
    }

    [Fact]
    public async Task ReadAsync_OnBytesThatAreNotAnImage_ThrowsTheSame400AsEveryOtherDecodeEntryPoint()
    {
        // 与「没找到」刻意区分开：这一条是对方给错了东西。输入是外来的（扫描或拍照回传），
        // 所以它与上传、编辑一样是一次被拒绝的请求（400），不是调用方的编程错误（未处理时 500）。
        var ex = await Should.ThrowAsync<ImageFormatException>(
            () => Reader.ReadAsync("this is not an image"u8.ToArray()));

        ex.HttpStatusCode.ShouldBe(400);
    }

    [Fact]
    public async Task ReadAsync_OnATruncatedImage_ThrowsTheFormatException()
    {
        var png = ToPng(Code());

        await Should.ThrowAsync<ImageFormatException>(() => Reader.ReadAsync(png[..(png.Length / 2)]));
    }

    [Fact]
    public async Task ReadAsync_WithoutBytes_ThrowsArgumentException()
    {
        // 空数组与 null 是调用方的编程错误，不是外来输入的问题：照旧是 ArgumentException。
        await Should.ThrowAsync<ArgumentException>(() => Reader.ReadAsync([]));
        await Should.ThrowAsync<ArgumentException>(() => Reader.ReadAsync(null!));
    }

    [Fact]
    public async Task ReadAsync_OnAnOversizedImage_RefusesBeforeDecodingIt()
    {
        // ★ 输入是外来的（对方扫描或拍照回传的），而尺寸写在文件头里、与文件大小无关：
        // 一张几百字节的 PNG 可以声称自己 60000×60000。这里用一张真的超宽但压得极小的图，
        // 断言它在解成像素之前就被拒掉。
        var oversized = new RasterImage(10_001, 8, Rgba32.White);
        var bytes = ToPng(oversized);

        bytes.Length.ShouldBeLessThan(5_000, "这张图本身很小 —— 危险的是它声明的尺寸，不是它的体积");

        var ex = await Should.ThrowAsync<ImageDecodeLimitExceededException>(() => Reader.ReadAsync(bytes));
        ex.HttpStatusCode.ShouldBe(400);
        ex.Message.ShouldContain("10000");
        ex.Message.ShouldNotContain("pixel decode limit", Case.Insensitive, "超的是边长上限，不是像素上限");
        ex.Limit.ShouldBeNull();
    }

    [Fact]
    public async Task ReadAsync_ReadsAWholePageScannedAt600Dpi_AboveTheModuleDecodeLimit()
    {
        // 600 dpi 的 Legal 整页是 5100 × 8400，约 4284 万像素，超过模块默认的 4000 万解码上限。
        // 纸质回路回来的正是这种页面，读码有自己更高的像素上限，不能因为模块上限是给缩略图定的就读不了。
        var page = new RasterImage(5100, 8400, Rgba32.White);
        ((long)page.Width * page.Height).ShouldBeGreaterThan(ImageDecodeGuard.DefaultMaxDecodePixels);
        new RasterCanvas(page).DrawImage(Code(pixelsPerModule: 12), new Point(4500, 200));

        var result = await Reader.ReadAsync(ToPng(page));

        result.Payload.ShouldBe(Payload);
    }

    [Fact]
    public async Task ReadAsync_OnAnImageAboveTheScanPixelLimit_ThrowsTheDecodeLimitException()
    {
        // 两边都在边长上限内，像素数却超过读码的上限（10000 × 7300 = 7300 万）。
        // 只有文件头的 PNG：尺寸写在头里，判超限不需要真的有这么多像素。
        var bytes = PngTestFiles.File(PngTestFiles.Chunk("IHDR", PngTestFiles.Header(10_000, 7_300)), PngTestFiles.Chunk("IEND", []));

        var ex = await Should.ThrowAsync<ImageDecodeLimitExceededException>(() => Reader.ReadAsync(bytes));
        ex.HttpStatusCode.ShouldBe(400);
        ex.Limit.ShouldBe(72_000_000L);
    }

    /// <summary>
    /// 边长检查只约束一帧：多页 TIFF 的次页可以声明任意尺寸（下面这份只有几百字节）。
    /// 读码只看首页，其余页既不解也不分配。
    /// </summary>
    [Fact]
    public async Task ReadAsync_OnAMultiPageTiff_DecodesOnlyTheFirstPage()
    {
        var bytes = TiffSamples.ClassicPages(pixelDataLimit: 64, (8, 8), (3000, 2000));

        var result = await Reader.ReadAsync(bytes);

        result.ShouldBe(QrCodeScanResult.NotFound);
    }

    [Fact]
    public void PureBarcodeHint_IsNeverSet()
    {
        // ★★★ ZXing 用 ContainsKey 读这个字典、**从不看值**，所以只要这个键在里面，
        // 无论值是 true 还是 false，纯码模式都是开的。
        // 这条断言的是「这个键不在里面」，不是「它的值是 false」——
        // 下一条证明这个区别是有后果的。
        var reader = QrCodeReader.CreateReader();

        reader.Options.Hints.ShouldNotContainKey(DecodeHintType.PURE_BARCODE);
    }

    [Fact]
    public async Task PureBarcodeHintWithAFalseValue_BreaksSkewedCodes()
    {
        // ★ 这条测的是 ZXing 的行为而不是本框架的代码，存在的理由是：
        // 上一条守的不变量只有在这个陷阱确实存在时才值钱。哪天 ZXing 改了语义，
        // 这里会红，那时上一条的注释也该跟着改 —— 而不是让一条没有理由的断言留在仓库里。
        var code = Code();
        var skewed = Rotate(code, 2f);

        var luminances = RasterProcessing.ToLuminance(skewed);

        var trapped = QrCodeReader.CreateReader();
        trapped.Options.Hints[DecodeHintType.PURE_BARCODE] = false;

        trapped.Decode(new BitmapLuminanceSource(luminances, skewed.Width, skewed.Height))
            .ShouldBeNull("值是 false，纯码模式却是开的 —— 这正是那个陷阱");

        // 同一张图，本框架的读取器读得出来。
        (await Reader.ReadAsync(ToPng(skewed))).Payload.ShouldBe(Payload);
    }

    [Fact]
    public void Reader_IsConfiguredForRotatedAndInvertedCodes()
    {
        // 倒置与反相不靠单独的重试级，靠这两个开关 —— 关掉了不会有测试以外的地方报错。
        var reader = QrCodeReader.CreateReader();

        reader.AutoRotate.ShouldBeTrue();
        reader.Options.TryInverted.ShouldBeTrue();
        reader.Options.TryHarder.ShouldBeTrue();
        reader.Options.PossibleFormats.ShouldBe([BarcodeFormat.QR_CODE]);
    }

    [Fact]
    public async Task Upscaling_RescuesACodeThatASinglePassMisses()
    {
        // ★ 这条同时守两件事：放大那一级**在**，而且它**在救东西**。
        // 只断言「整体读得出来」区分不了「有这一级」和「第一级本来就够」——
        // 那样删掉它测试照样绿，而它就成了没人敢动也没人知道还需不需要的死代码。
        // 参数取自实测：整页拍照（光照渐变）+ 1.5 度歪斜 + 模糊 + 每模块 1.9 个采样像素。
        var hard = PhotographedAtLowResolution();

        QrCodeReader.DecodeSinglePass(BitmapLuminanceSource.FromImage(hard)).ShouldBeNull(
            "这个夹具必须是第一级读不出来的，否则本测试退化成恒真");

        var result = await Reader.ReadAsync(ToPng(hard));

        result.Payload.ShouldBe(Payload);
    }

    [Fact]
    public void LuminanceSource_HoldsTheBt709LuminanceOfTheImage()
    {
        var image = Noise(37, 23);

        BitmapLuminanceSource.FromImage(image).Matrix.ShouldBe(RasterProcessing.ToLuminance(image));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void LuminanceUpscale_MatchesNearestNeighbourResizeOfTheImage(int factor)
    {
        // 放大那一级直接放大亮度平面（每像素 1 字节），而不是先放大 RGBA 再取亮度（每像素 4 + 1 字节）：
        // 两条路给 ZXing 的字节必须完全相同，否则「放大这一级救回多少」的实测结论就不再适用。
        var image = Noise(37, 23);

        var upscaled = BitmapLuminanceSource.FromImage(image).Upscale(factor, CancellationToken.None);

        upscaled.Width.ShouldBe(image.Width * factor);
        upscaled.Height.ShouldBe(image.Height * factor);
        var resized = RasterProcessing.Resize(image, image.Width * factor, image.Height * factor, ResamplingFilter.NearestNeighbor);
        upscaled.Matrix.ShouldBe(RasterProcessing.ToLuminance(resized));
    }

    [Fact]
    public void LuminanceUpscale_HonoursCancellation()
    {
        var source = BitmapLuminanceSource.FromImage(Noise(8, 8));

        Should.Throw<OperationCanceledException>(() => source.Upscale(3, new CancellationToken(canceled: true)));
    }

    /// <summary>每个像素颜色各不相同的图：亮度或位置哪里错了一个都看得出来。</summary>
    private static RasterImage Noise(int width, int height)
    {
        var random = new Random(20261129);
        var image = new RasterImage(width, height);
        foreach (ref var pixel in image.GetPixelSpan())
        {
            pixel = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
        }

        return image;
    }

    /// <summary>造一张「用手机拍下来的整页」：光照渐变 + 歪斜 + 模糊 + 粗采样。</summary>
    /// <remarks>光照渐变而非二值化，正是 <c>GlobalHistogramBinarizer</c> 顶不住的那一类。</remarks>
    private static RasterImage PhotographedAtLowResolution()
    {
        const int printedPixelsPerModule = 12;
        const double scanPixelsPerModule = 1.9;

        var printed = Code(printedPixelsPerModule);
        var skewed = Rotate(printed, 1.5f);

        var scanned = (int)Math.Round(skewed.Width * scanPixelsPerModule / printedPixelsPerModule);
        var photo = PaperChain.BoxResize(RasterProcessing.GaussianBlur(skewed, 1.5f), scanned, scanned);

        for (var y = 0; y < photo.Height; y++)
        {
            var row = photo.GetRowSpan(y);
            for (var x = 0; x < row.Length; x++)
            {
                var falloff = 0.35 + (0.65 * (1.0 - ((double)(x + y) / (photo.Height * 2))));
                var value = (byte)Math.Clamp(row[x].R * falloff, 0, 255);
                row[x] = new Rgba32(value, value, value);
            }
        }

        return photo;
    }
}
