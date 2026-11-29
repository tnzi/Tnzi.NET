namespace Tnzi.Imaging.Tests;

public class BitmapExtensionsTests
{
    private static RasterImage CreateTestImage(int width = 100, int height = 100) => new(width, height, Rgba32.White);

    private static byte[] Png(RasterImage image) => ImageCodec.EncodePng(image);

    // ==================== Load Tests ====================

    [Fact]
    public void LoadFromBytes_ValidPng_ReturnsImage()
    {
        var loaded = BitmapExtensions.LoadFromBytes(Png(CreateTestImage(50, 50)));

        loaded.Width.ShouldBe(50);
        loaded.Height.ShouldBe(50);
        loaded[25, 25].ShouldBe(Rgba32.White);
    }

    [Fact]
    public void LoadFromStream_ValidPng_ReturnsImage()
    {
        using var ms = new MemoryStream(Png(CreateTestImage(60, 40)));

        var loaded = BitmapExtensions.LoadFromStream(ms);
        loaded.Width.ShouldBe(60);
        loaded.Height.ShouldBe(40);
    }

    [Fact]
    public async Task LoadFromBytesAsync_ValidPng_ReturnsImage()
    {
        var loaded = await BitmapExtensions.LoadFromBytesAsync(Png(CreateTestImage(30, 30)));

        loaded.Width.ShouldBe(30);
        loaded.Height.ShouldBe(30);
    }

    [Fact]
    public async Task LoadFromStreamAsync_ValidPng_ReturnsImage()
    {
        using var ms = new MemoryStream(Png(CreateTestImage(45, 35)));

        var loaded = await BitmapExtensions.LoadFromStreamAsync(ms);
        loaded.Width.ShouldBe(45);
        loaded.Height.ShouldBe(35);
    }

    [Fact]
    public void LoadFromBytes_NotAnImage_ThrowsTheFormatException()
    {
        Should.Throw<UnknownImageFormatException>(() => BitmapExtensions.LoadFromBytes([1, 2, 3, 4, 5, 6, 7, 8]));
    }

    // ==================== Resize Tests ====================

    [Fact]
    public void Resize_Max_KeepsTheAspectRatioWithinTheBox()
    {
        var resized = CreateTestImage(200, 100).Resize(100, 100);

        resized.Width.ShouldBe(100);
        resized.Height.ShouldBe(50);
    }

    [Fact]
    public void Resize_Stretch_HitsTheExactSize()
    {
        var resized = CreateTestImage(200, 100).Resize(30, 70, ResizeMode.Stretch);

        resized.Width.ShouldBe(30);
        resized.Height.ShouldBe(70);
    }

    [Fact]
    public void Resize_DoesNotTouchTheSource()
    {
        var image = CreateTestImage(200, 200);
        _ = image.Resize(100, 100);

        image.Width.ShouldBe(200);
    }

    [Fact]
    public void Resize_ByScale_ReturnsScaledSize()
    {
        var resized = CreateTestImage(200, 100).Resize(0.5f);

        resized.Width.ShouldBe(100);
        resized.Height.ShouldBe(50);
    }

    [Fact]
    public void Resize_InvalidScale_Throws()
    {
        var image = CreateTestImage();
        Should.Throw<ArgumentException>(() => image.Resize(0f));
        Should.Throw<ArgumentException>(() => image.Resize(1.5f));
        Should.Throw<ArgumentException>(() => image.Resize(float.NaN));
    }

    [Fact]
    public void ResizeToFit_SmallerThanMax_ReturnsCopy()
    {
        var image = CreateTestImage(50, 50);
        var result = image.ResizeToFit(100, 100);

        result.Width.ShouldBe(50);
        result.Height.ShouldBe(50);
        result.ShouldNotBeSameAs(image);
    }

    [Fact]
    public void ResizeToFit_LargerThanMax_ScalesDown()
    {
        var result = CreateTestImage(200, 100).ResizeToFit(100, 100);

        result.Width.ShouldBe(100);
        result.Height.ShouldBe(50);
    }

    [Fact]
    public void ResizeToFit_AVeryWideImage_KeepsTheRequestedWidth()
    {
        // 较短的一边按比例取整会截断；它不能反过来把较长的一边拉低（旧实现把 12000×3 缩到 11000 宽时得到 8000）。
        var result = CreateTestImage(12000, 3).ResizeToFit(11000, 3);

        result.Width.ShouldBe(11000);
        result.Height.ShouldBe(3);
    }

    [Fact]
    public void Resize_UpscalingPastThePixelLimit_IsRefused()
    {
        Should.Throw<ImageDecodeLimitExceededException>(() => CreateTestImage(10, 10).Resize(100_000, 100_000, ResizeMode.Stretch));
    }

    // ==================== Crop Tests ====================

    [Fact]
    public void Crop_ValidRegion_ReturnsCroppedImage()
    {
        var image = CreateTestImage(100, 100);
        image[10, 10] = Rgba32.Black;

        var cropped = image.Crop(10, 10, 50, 50);
        cropped.Width.ShouldBe(50);
        cropped.Height.ShouldBe(50);
        cropped[0, 0].ShouldBe(Rgba32.Black);
    }

    [Fact]
    public void Crop_OutOfBounds_Throws()
    {
        var image = CreateTestImage(100, 100);
        Should.Throw<ArgumentException>(() => image.Crop(80, 80, 50, 50));
        Should.Throw<ArgumentException>(() => image.Crop(-1, 0, 10, 10));
    }

    [Fact]
    public void CropFromCenter_ReturnsCorrectSize()
    {
        var cropped = CreateTestImage(100, 100).CropFromCenter(50, 50);

        cropped.Width.ShouldBe(50);
        cropped.Height.ShouldBe(50);
    }

    // ==================== Compress / Format Conversion Tests ====================

    [Fact]
    public void CompressAsJpeg_ReturnsJpegThatDecodesToTheSameSize()
    {
        var bytes = CreateTestImage(64, 48).CompressAsJpeg(85);

        bytes[0].ShouldBe((byte)0xFF);
        bytes[1].ShouldBe((byte)0xD8);
        ImageCodec.Identify(bytes).ShouldBe(new ImageInfo(ImageCodec.DetectFormat(bytes)!, 64, 48));
    }

    [Fact]
    public void CompressAsPng_RoundTripsExactly()
    {
        var image = CreateTestImage(20, 10);
        image[3, 4] = new Rgba32(1, 2, 3, 4);

        var decoded = ImageCodec.Decode(image.CompressAsPng());
        decoded.GetPixelSpan().ToArray().ShouldBe(image.GetPixelSpan().ToArray());
    }

    [Fact]
    public void CompressAsPng_RejectsAnOutOfRangeLevel()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => CreateTestImage().CompressAsPng(10));
    }

    [Fact]
    public void ToJpeg_ReturnsJpegBytes()
    {
        var bytes = CreateTestImage().ToJpeg(90);

        bytes[0].ShouldBe((byte)0xFF);
        bytes[1].ShouldBe((byte)0xD8);
    }

    [Fact]
    public void ToPng_ReturnsPngBytes()
    {
        var bytes = CreateTestImage().ToPng();

        bytes[0].ShouldBe((byte)0x89);
        bytes[1].ShouldBe((byte)0x50);
    }

    [Fact]
    public void ToWebP_IsLossless_AndKeepsTransparency()
    {
        var image = CreateTestImage(16, 16);
        image[5, 5] = new Rgba32(10, 20, 30, 40);

        var bytes = image.ToWebP();

        // WebP magic: RIFF....WEBP
        bytes[0].ShouldBe((byte)'R');
        bytes[8].ShouldBe((byte)'W');
        ImageCodec.Decode(bytes).GetPixelSpan().ToArray().ShouldBe(image.GetPixelSpan().ToArray());
    }

    // ==================== Thumbnail Tests ====================

    [Fact]
    public void GenerateThumbnail_ReturnsScaledImage()
    {
        var thumb = CreateTestImage(200, 200).GenerateThumbnail(50, 50);

        thumb.Width.ShouldBe(50);
        thumb.Height.ShouldBe(50);
    }

    [Fact]
    public void GenerateSquareThumbnail_ReturnsSquare()
    {
        var thumb = CreateTestImage(200, 100).GenerateSquareThumbnail(50);

        thumb.Width.ShouldBe(50);
        thumb.Height.ShouldBe(50);
    }

    // ==================== Watermark Tests ====================

    [Fact]
    public void AddTextWatermark_DrawsSomething_WithoutTouchingTheSource()
    {
        var image = new RasterImage(200, 200, Rgba32.Black);

        var result = image.AddTextWatermark("Test", 16, position: WatermarkPosition.Center, opacity: 1f);

        result.Width.ShouldBe(200);
        result.Height.ShouldBe(200);
        result.GetPixelSpan().ToArray().Any(p => p != Rgba32.Black).ShouldBeTrue("The watermark text left no ink.");
        image.GetPixelSpan().ToArray().All(p => p == Rgba32.Black).ShouldBeTrue("The source image was modified.");
    }

    [Fact]
    public void AddImageWatermark_BlendsAtTheGivenOpacity()
    {
        var image = new RasterImage(200, 200, Rgba32.Black);
        var watermark = new RasterImage(30, 30, Rgba32.White);

        var result = image.AddImageWatermark(watermark, WatermarkPosition.Center, 0.5f);

        var center = result[100, 100];
        ((int)center.R).ShouldBeInRange(126, 129);
        result[0, 0].ShouldBe(Rgba32.Black);
    }

    // ==================== Perceptual Hash Tests ====================

    [Fact]
    public void PerceptualHash_IsStableAndSeparatesDifferentImages()
    {
        var left = new RasterImage(64, 64, Rgba32.White);
        for (var y = 0; y < 64; y++)
        {
            left.GetRowSpan(y)[..32].Fill(Rgba32.Black);
        }

        var right = new RasterImage(64, 64, Rgba32.White);
        for (var y = 0; y < 64; y++)
        {
            right.GetRowSpan(y)[32..].Fill(Rgba32.Black);
        }

        left.ComputePerceptualHash().ShouldBe(left.Clone().ComputePerceptualHash());
        BitmapExtensions.HammingDistance(left.ComputePerceptualHash(), right.ComputePerceptualHash()).ShouldBeGreaterThan(32);
    }
}
