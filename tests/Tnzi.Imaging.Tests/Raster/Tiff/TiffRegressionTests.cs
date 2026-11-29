using System.Diagnostics;
using System.IO.Compression;
using Tnzi.Imaging.Raster.Codecs.Tiff;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 手工构造的恶意与畸形 TIFF：每一个都对应一类已知的攻击（2026 年 ImageSharp 的 TIFF / CCITT 公告与 3.2.0 的加固提交）
/// 或者解码器里的一道检查。断言它们以允许的方式结束，并且在该结束的地方结束。
/// </summary>
public class TiffRegressionTests
{
    private const string AssetDirectory = "Raster/Tiff/Assets";

    private const ushort CompressionNone = 1;
    private const ushort CompressionMh = 2;
    private const ushort CompressionT4 = 3;
    private const ushort CompressionT6 = 4;
    private const ushort CompressionLzw = 5;
    private const ushort CompressionPackBits = 32773;
    private const ushort CompressionDeflate = 8;
    private const ushort WhiteIsZero = 0;
    private const ushort BlackIsZero = 1;
    private const ushort Palette = 3;

    // T.4 码字
    private const string Eol = "000000000001";
    private const string ModeHorizontal = "001";
    private const string White0 = "00110101";
    private const string White8 = "10011";
    private const string White16 = "101010";
    private const string White2 = "0111";
    private const string White4 = "1011";
    private const string Black9 = "000100";
    private const string Black12 = "0000111";
    private const string Black48 = "000001100100";
    private const string BlackMakeup1728 = "0000001100101";
    private const string White56 = "01011001";
    private const string WhiteMakeup1216 = "011011000";
    private const string WhiteMakeup1728 = "010011011";
    private const string Black0 = "0000110111";
    private const string White1 = "000111";
    private const string Black1 = "010";

    private static readonly ImageDecodeOptions Options = new() { MaxPixels = 4_000_000 };

    // ---- BigTIFF（GHSA-wmxv-xphr-5c9g） ------------------------------------------------------------

    [Theory]
    [InlineData("unsupported/bigtiff-le.tif")]
    [InlineData("unsupported/bigtiff-be.tif")]
    public void BigTiff_IsUnsupported_WithAHelpfulMessage(string fixture)
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/{fixture}");

        TiffDecoder.Instance.IsMatch(data).ShouldBeTrue();
        var decode = Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Decode(data, Options, CancellationToken.None));
        var identify = Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Identify(data, Options));

        decode.Message.ShouldBe("BigTIFF is not supported. Save the image as a classic TIFF, PNG or JPEG.");
        identify.Message.ShouldBe(decode.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BigTiff_PublicSampleDeclaringFiveBillionEntries_IsRejectedWithoutReadingThem(bool bigEndian)
    {
        // 公开的 24 字节样本：BigTIFF 文件头，第一个 IFD 在 16，声明 0x12A05F200（约 50 亿）个条目。
        byte[] data = bigEndian
            ? [0x4D, 0x4D, 0x00, 0x2B, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10,
               0x00, 0x00, 0x00, 0x01, 0x2A, 0x05, 0xF2, 0x00]
            : [0x49, 0x49, 0x2B, 0x00, 0x08, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
               0x00, 0xF2, 0x05, 0x2A, 0x01, 0x00, 0x00, 0x00];

        var watch = Stopwatch.StartNew();
        Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Decode(data, Options, CancellationToken.None));
        Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Identify(data, Options));
        Should.Throw<UnknownImageFormatException>(() => ImageCodec.Identify(data));

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    // ---- IFD 解析 -------------------------------------------------------------------------------------

    [Fact]
    public void DirectoryEntryCountLargerThanTheFile_IsCorrupt()
    {
        var data = Gray8(8, 8).Build(declaredEntryCount: 0xFFFF);

        var ex = ShouldHaveCorruptHeader(data);
        ex.Message.ShouldContain("65535 entries");
    }

    [Fact]
    public void DirectoryEntryCountAboveTheCap_IsCorrupt()
    {
        var builder = Gray8(8, 8);
        for (var i = 0; i < TiffDirectory.MaxEntries; i++)
        {
            builder.Short((ushort)(40000 + i), 1);
        }

        ShouldHaveCorruptHeader(builder.Build()).Message.ShouldContain($"at most {TiffDirectory.MaxEntries}");
    }

    [Fact]
    public void FirstDirectoryOffsetOutsideTheFile_IsCorrupt()
    {
        byte[] data = [0x49, 0x49, 0x2A, 0x00, 0xF0, 0xFF, 0xFF, 0x7F, 0, 0, 0, 0];

        ShouldHaveCorruptHeader(data);
    }

    [Fact]
    public void FieldValuesPastTheEndOfTheFile_AreCorrupt()
    {
        // StripOffsets 声明 2^32 - 1 个 LONG：个数 × 4 用 64 位算，不会绕回成一个小数。
        var data = Gray8(8, 8, offsetsOverride: (0xFFFFFFFF, 8)).Build();

        ShouldHaveCorruptHeader(data).Message.ShouldContain("extend past the end of the file");
    }

    [Fact]
    public void DuplicateTags_TheFirstOneWins()
    {
        var builder = Gray8(8, 8);
        builder.Long(TiffTag.ImageWidth, 9999);
        var data = builder.Build();

        // 生成器按标签排序、同标签保持追加顺序：第一个 ImageWidth 是 8。
        var image = TiffDecoder.Instance.Decode(data, Options, CancellationToken.None);

        image.Width.ShouldBe(8);
    }

    [Fact]
    public void UnknownTagsWithBrokenOffsets_AreIgnored()
    {
        var builder = Gray8(8, 8);
        builder.Raw(700, 1, 0x7FFFFFFF, 0xFFFFFFF0); // XMP：长度与偏移都指向文件之外
        builder.Raw(34665, 13, 1, 0xFFFFFFF0); // EXIF IFD 指针
        builder.Raw(50000, 99, 5, 0); // 不认识的字段类型

        var image = TiffDecoder.Instance.Decode(builder.Build(), Options, CancellationToken.None);

        image.Width.ShouldBe(8);
    }

    [Fact]
    public void SelfReferencingDirectoryChain_IsNeverFollowed()
    {
        var builder = Gray8(8, 8);
        builder.NextIfdOffset = 8;

        var image = TiffDecoder.Instance.Decode(builder.Build(), Options, CancellationToken.None);

        image.Height.ShouldBe(8);
    }

    // ---- 条带与分块 -----------------------------------------------------------------------------------

    [Fact]
    public void StripByteCountPastTheEnd_IsCorrupt()
    {
        var data = Gray8(8, 8, byteCountOverride: 1000).Build();

        ShouldBeCorrupt(data).Message.ShouldContain("extends past the end of the file");
    }

    [Fact]
    public void StripOffsetPastTheEnd_IsCorrupt()
    {
        var builder = new TiffBuilder();
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 8).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Photometric, BlackIsZero).Long(TiffTag.StripOffsets, 0xFFFFFFF0).Long(TiffTag.StripByteCounts, 64);

        ShouldBeCorrupt(builder.Build());
    }

    [Fact]
    public void FewerStripOffsetsThanTheGeometryNeeds_IsCorrupt()
    {
        var builder = Gray8(8, 8);
        builder.Long(TiffTag.RowsPerStrip, 1);

        ShouldHaveCorruptHeader(builder.Build()).Message.ShouldContain("needs 8 strip offsets");
    }

    [Fact]
    public void MissingStripByteCounts_IsComputedForAnUncompressedSingleStrip()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(Enumerable.Repeat((byte)0x80, 64).ToArray());
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 8).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Photometric, BlackIsZero).Long(TiffTag.StripOffsets, offset);

        var image = TiffDecoder.Instance.Decode(builder.Build(), Options, CancellationToken.None);

        image[7, 7].ShouldBe(new Rgba32(0x80, 0x80, 0x80));
    }

    [Fact]
    public void MissingStripByteCounts_IsCorruptWhenCompressed()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[16]);
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 8).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Compression, CompressionLzw).Short(TiffTag.Photometric, BlackIsZero).Long(TiffTag.StripOffsets, offset);

        ShouldHaveCorruptHeader(builder.Build()).Message.ShouldContain("no strip byte counts");
    }

    [Fact]
    public void HugeDimensionsInATinyFile_AreRejectedByTheLimitBeforeAllocating()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[16]);
        builder.Long(TiffTag.ImageWidth, 50_000).Long(TiffTag.ImageLength, 50_000).Short(TiffTag.BitsPerSample, 8, 8, 8)
            .Short(TiffTag.SamplesPerPixel, 3).Short(TiffTag.Photometric, 2)
            .Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, 16);
        var data = builder.Build();

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => TiffDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan(1_000_000);

        // 只读文件头的 Identify 照实报出尺寸，由调用方决定。
        TiffDecoder.Instance.Identify(data, ImageDecodeOptions.Default).Pixels.ShouldBe(2_500_000_000L);
    }

    [Fact]
    public void HugeTileForATinyImage_IsCorrupt()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[16]);
        builder.Long(TiffTag.ImageWidth, 1).Long(TiffTag.ImageLength, 1).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Photometric, BlackIsZero)
            .Long(TiffTag.TileWidth, 65_536).Long(TiffTag.TileLength, 65_536)
            .Long(TiffTag.TileOffsets, offset).Long(TiffTag.TileByteCounts, 16);

        var before = GC.GetAllocatedBytesForCurrentThread();
        ShouldHaveCorruptHeader(builder.Build()).Message.ShouldContain("out of proportion");
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000);
    }

    [Fact]
    public void TileWithOnlyOneDimension_IsCorrupt()
    {
        var builder = Gray8(8, 8);
        builder.Long(TiffTag.TileWidth, 16);

        ShouldHaveCorruptHeader(builder.Build());
    }

    // ---- 调色板 ---------------------------------------------------------------------------------------

    [Fact]
    public void ColorMapShorterThanRequired_IsCorrupt()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[64]);
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 8).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Photometric, Palette).Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, 64)
            .Short(TiffTag.ColorMap, new uint[3 * 16]);

        ShouldHaveCorruptHeader(builder.Build()).Message.ShouldContain("need 768");
    }

    [Fact]
    public void PaletteImageWithoutColorMap_IsCorrupt()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[64]);
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 8).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Photometric, Palette).Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, 64);

        ShouldHaveCorruptHeader(builder.Build()).Message.ShouldContain("no ColorMap");
    }

    // ---- CCITT（GHSA-jj3q-cwqj-842r、GHSA-v76p-62qx-wwq2） ------------------------------------------

    [Theory]
    [InlineData(CompressionMh)]
    [InlineData(CompressionT4)]
    [InlineData(CompressionT6)]
    public void CcittRunPastTheRowWidth_IsDroppedAndTheRowEndsWhite(ushort compression)
    {
        // 8 像素宽的行：白 2、黑 9。黑色游程越过行尾：与 libtiff 一样丢掉它、这一行剩下的部分留白，
        // 不是截到行尾（那样 2..7 会是黑的），更不是越界写，也不让整张图失败。
        var stream = CcittRow(compression, White2, Black9);

        var image = TiffDecoder.Instance.Decode(Bilevel(8, 1, compression, stream), Options, CancellationToken.None);

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Theory]
    [InlineData(CompressionMh)]
    [InlineData(CompressionT4)]
    [InlineData(CompressionT6)]
    public void CcittMakeupChainSummingPastTheWidth_IsDroppedInBoundedTime(ushort compression)
    {
        // 3000 像素宽：白 2，然后一万个黑色组合码 1728。累加值每一步都截到剩余宽度 + 1，
        // 不会形成一个 1728 万像素的游程；越界的黑色游程被丢掉，这一行是白的。
        var codes = new[] { White2 }.Concat(Enumerable.Repeat(BlackMakeup1728, 10_000)).Append(Black0).ToArray();
        var stream = CcittRow(compression, codes);

        var watch = Stopwatch.StartNew();
        var image = TiffDecoder.Instance.Decode(Bilevel(3000, 1, compression, stream), Options, CancellationToken.None);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Theory]
    [InlineData(CompressionMh)]
    [InlineData(CompressionT4)]
    [InlineData(CompressionT6)]
    public void CcittMakeupChainThatFitsTheWidth_Decodes(ushort compression)
    {
        // 对照：1728 + 1216 + 56 = 3000，恰好一行白色。
        var stream = CcittRow(compression, WhiteMakeup1728, WhiteMakeup1216, White56);

        var image = TiffDecoder.Instance.Decode(Bilevel(3000, 1, compression, stream), Options, CancellationToken.None);

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Fact]
    public void TiledG4_DecodesRowsAtTheTileWidthNotTheImageWidth()
    {
        // 64×16 的图分成四个 16×16 的分块（报告者样本的形状：分块比图像窄）。每个分块的码流按 64 像素一行编码：
        // 白 16、黑 48。按分块宽度解码，黑色游程越过分块的行尾而被丢掉，整张图是白的；
        // 旧实现按图像宽度解码、按分块宽度分配缓冲区，于是越界写。
        var tooWide = Ccitt(ModeHorizontal, White16, Black48);
        var image = TiffDecoder.Instance.Decode(TiledBilevel(64, 16, 16, 16, CompressionT6, tooWide), Options, CancellationToken.None);
        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);

        // 对照：按分块宽度编码（每行：水平模式，白 4、黑 12），每个分块的每一行都是 4 白 12 黑。
        var rows = Enumerable.Range(0, 16).SelectMany(_ => new[] { ModeHorizontal, White4, Black12 }).ToArray();
        image = TiffDecoder.Instance.Decode(TiledBilevel(64, 16, 16, 16, CompressionT6, Ccitt(rows)), Options, CancellationToken.None);
        image[0, 0].ShouldBe(Rgba32.White);
        image[4, 15].ShouldBe(Rgba32.Black);
        image[16, 3].ShouldBe(Rgba32.White);
        image[63, 8].ShouldBe(Rgba32.Black);
    }

    [Theory]
    [InlineData(CompressionMh)]
    [InlineData(CompressionT4)]
    [InlineData(CompressionT6)]
    public void CcittInvalidCodeOnEveryRow_DecodesAsWhiteInBoundedTime(ushort compression)
    {
        // 「00000001」既不是游程码也不是 EOL：每一行都在原地遇到坏码。
        // 坏行留白、解码继续（与 libtiff 一样），而行数由条带高度决定，不会原地空转。
        var stream = Enumerable.Repeat((byte)0x01, 4096).ToArray();

        var watch = Stopwatch.StartNew();
        var image = TiffDecoder.Instance.Decode(Bilevel(64, 1000, compression, stream), Options, CancellationToken.None);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Theory]
    [InlineData(CompressionMh)]
    [InlineData(CompressionT4)]
    [InlineData(CompressionT6)]
    public void CcittRowWithAChangeAtEveryPixelThatEndsInsideABlackRun_FitsTheChangeList(ushort compression)
    {
        // 3 像素宽：白 0、黑 1、白 1，然后数据在黑色游程里结束。每个像素都是一个变化（0、1、2，奇数个），
        // 收尾时再补一个长度为 0 的黑色游程（与 libtiff 一样），变化列表变成行宽 + 1 = 4 项，后面还要放 3 个哨兵。
        // 变化列表按行宽 + 3 分配的话，写哨兵时越界。libtiff（ImageMagick）解出来是黑、白、白。
        var stream = compression == CompressionT6
            ? Ccitt(ModeHorizontal, White0, Black1, ModeHorizontal, White1)
            : CcittRow(compression, White0, Black1, White1);

        var image = TiffDecoder.Instance.Decode(Bilevel(3, 1, compression, stream), Options, CancellationToken.None);

        image.GetPixelSpan().ToArray().ShouldBe([Rgba32.Black, Rgba32.White, Rgba32.White]);
    }

    [Fact]
    public void CcittDataEndingEarly_LeavesTheRestWhite()
    {
        // 8×4 的 T.6 图只有一行数据（V0 之前全白），其余三行没有数据：按白色补齐，不报错。
        var stream = Ccitt(ModeHorizontal, White8, Black0);

        var image = TiffDecoder.Instance.Decode(Bilevel(8, 4, CompressionT6, stream), Options, CancellationToken.None);

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.White);
    }

    [Fact]
    public void CcittWithMoreThanOneBitPerSample_IsUnsupported()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[8]);
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 1).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Compression, CompressionT6).Short(TiffTag.Photometric, WhiteIsZero)
            .Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, 8);

        ShouldBeUnsupported(builder.Build());
    }

    [Fact]
    public void T4UncompressedMode_IsUnsupported()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(Ccitt(Eol, White8));
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 1)
            .Short(TiffTag.Compression, CompressionT4).Short(TiffTag.Photometric, WhiteIsZero)
            .Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, 3).Long(TiffTag.T4Options, 2);

        ShouldBeUnsupported(builder.Build()).Message.ShouldContain("uncompressed mode");
    }

    // ---- LZW 与 PackBits ------------------------------------------------------------------------------

    [Fact]
    public void LzwStripThatExpandsFarBeyondItsSize_StopsAtTheStripSize()
    {
        // 每个码都是 KwKwK（上一个串再加一个 0），串长 2、3、4……一轮就能「解出」七百万字节；
        // 重复十轮，几十 KB 的输入声称有约 7000 万字节。条带只有 64×64 = 4096 字节：写满即停，不报错。
        var stream = LzwBomb(rounds: 10);
        stream.Length.ShouldBeLessThan(100_000);

        var watch = Stopwatch.StartNew();
        var image = TiffDecoder.Instance.Decode(Gray8Compressed(64, 64, CompressionLzw, stream), Options, CancellationToken.None);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == Rgba32.Black);
    }

    [Fact]
    public void LzwCodeBeforeItIsDefined_IsCorrupt()
    {
        var stream = new MsbBitWriter().Value(256, 9).Value(65, 9).Value(300, 9).Value(257, 9).ToArray();

        ShouldBeCorrupt(Gray8Compressed(8, 8, CompressionLzw, stream)).Message.ShouldContain("before it is defined");
    }

    [Fact]
    public void OldStyleLzw_IsUnsupported()
    {
        // 低位在前的清表码 256：第一个字节 0x00，第二个字节最低位为 1。
        byte[] stream = [0x00, 0x01, 0x00, 0x00];

        ShouldBeUnsupported(Gray8Compressed(8, 8, CompressionLzw, stream)).Message.ShouldContain("Old-style");
    }

    [Fact]
    public void PackBitsRunsPastTheStrip_StopAtTheStripSize()
    {
        // 每对字节「重复 128 次 0x55」，二十对是 2560 字节，条带只有 8×8 = 64 字节；
        // 最后再放一个声称还有 128 个字面字节、实际只剩 2 个的控制字节。
        var stream = Enumerable.Range(0, 20).SelectMany(_ => new byte[] { 0x81, 0x55 }).Concat(new byte[] { 0x7F, 1, 2 }).ToArray();

        var image = TiffDecoder.Instance.Decode(Gray8Compressed(8, 8, CompressionPackBits, stream), Options, CancellationToken.None);

        image.GetPixelSpan().ToArray().ShouldAllBe(p => p == new Rgba32(0x55, 0x55, 0x55));
    }

    [Fact]
    public void PackBitsLiteralRunPastTheInput_IsPadded()
    {
        byte[] stream = [0x7F, 9, 9, 9];

        var image = TiffDecoder.Instance.Decode(Gray8Compressed(8, 8, CompressionPackBits, stream), Options, CancellationToken.None);

        image[2, 0].ShouldBe(new Rgba32(9, 9, 9));
        image[3, 0].ShouldBe(Rgba32.Black);
    }

    // ---- 不支持的变体 ---------------------------------------------------------------------------------

    [Fact]
    public void JpegCompressed_IsUnsupported()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/unsupported/jpeg.tif");

        ShouldBeUnsupported(data).Message.ShouldBe("JPEG-compressed TIFF is not supported.");
    }

    [Fact]
    public void FloatingPointSamples_AreUnsupported()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/unsupported/float32.tif");

        ShouldBeUnsupported(data);
    }

    [Theory]
    [InlineData(TiffTag.Predictor, 3u)]
    [InlineData(TiffTag.SampleFormat, 2u)]
    [InlineData(TiffTag.SampleFormat, 3u)]
    [InlineData(TiffTag.Photometric, 6u)]
    [InlineData(TiffTag.Photometric, 8u)]
    [InlineData(TiffTag.Compression, 34712u)]
    [InlineData(TiffTag.Compression, 7u)]
    public void UnsupportedTagValues_AreUnsupported(ushort tag, uint value)
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[64]);
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, 8).Short(TiffTag.BitsPerSample, 8)
            .Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, 64);
        builder.Short(TiffTag.Compression, tag == TiffTag.Compression ? value : CompressionLzw);
        builder.Short(TiffTag.Photometric, tag == TiffTag.Photometric ? value : BlackIsZero);
        if (tag is not (TiffTag.Compression or TiffTag.Photometric))
        {
            builder.Short(tag, value);
        }

        ShouldBeUnsupported(builder.Build());
    }

    [Fact]
    public void DifferentBitDepthsPerSample_AreUnsupported()
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[64]);
        builder.Long(TiffTag.ImageWidth, 4).Long(TiffTag.ImageLength, 4).Short(TiffTag.BitsPerSample, 8, 16, 8)
            .Short(TiffTag.SamplesPerPixel, 3).Short(TiffTag.Photometric, 2)
            .Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, 64);

        ShouldBeUnsupported(builder.Build());
    }

    // ---- 资源上限：重叠的条带、工作内存、条带个数 ------------------------------------------------------

    /// <summary>
    /// 每一行一个 8×1 的条带，两千个条带全都指向同一段 512 KB 的数据；数据专挑解压器「消耗输入却不产出」的路径。
    /// 文件只有约 540 KB，声明的输入总量却是 1 GB。
    /// </summary>
    public static TheoryData<ushort, ushort, ushort, string> SharedStripPayloads() => new()
    {
        { CompressionT4, 1, 1, "no EOL anywhere (0xFF)" },
        { CompressionT6, 1, 1, "VL1 that never advances" },
        { CompressionMh, 1, 1, "alternating zero-length runs" },
        { CompressionLzw, 8, 1, "clear codes only" },
        { CompressionPackBits, 8, 1, "no-op control bytes" },
        { CompressionNone, 8, 2, "uncompressed with FillOrder 2" },
        { CompressionDeflate, 8, 1, "zlib stream followed by padding" }
    };

    [Theory]
    [MemberData(nameof(SharedStripPayloads))]
    public void ThousandsOfStripsSharingOneLargePayload_DecodeInTimeProportionalToTheirPixels(ushort compression, ushort bitsPerSample, ushort fillOrder, string payload)
    {
        const int strips = 2000;
        const int shared = 512 * 1024;
        var data = SharedPayload(compression, shared);
        var builder = new TiffBuilder();
        var offset = builder.Append(data);
        builder.Long(TiffTag.ImageWidth, 8).Long(TiffTag.ImageLength, strips).Short(TiffTag.BitsPerSample, bitsPerSample)
            .Short(TiffTag.Compression, compression).Short(TiffTag.Photometric, bitsPerSample == 1 ? WhiteIsZero : BlackIsZero)
            .Short(TiffTag.FillOrder, fillOrder).Long(TiffTag.RowsPerStrip, 1)
            .Long(TiffTag.StripOffsets, Enumerable.Repeat(offset, strips).ToArray())
            .Long(TiffTag.StripByteCounts, Enumerable.Repeat((uint)shared, strips).ToArray());
        var file = builder.Build();

        // 修复前这些输入要 1 到 25 秒；现在每个条带交给解压器的输入按它的输出大小截断，几十毫秒。
        var watch = Stopwatch.StartNew();
        var image = TiffDecoder.Instance.Decode(file, Options, CancellationToken.None);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5), payload);

        image.Height.ShouldBe(strips);
    }

    [Fact]
    public void SegmentInput_IsCappedByTheWorstLegitimateExpansionOfItsOutput()
    {
        // 64 字节的输出：不压缩 64、LZW 1.5 倍、PackBits 与 Deflate 2 倍、传真每像素 2 字节加每行 8 字节，各加 64 字节余量。
        TiffSegmentDecoder.MaxInput(TiffCompression.None, 64, 8, 8).ShouldBe(64);
        TiffSegmentDecoder.MaxInput(TiffCompression.Lzw, 64, 8, 8).ShouldBe(96 + 64);
        TiffSegmentDecoder.MaxInput(TiffCompression.PackBits, 64, 8, 8).ShouldBe(128 + 64);
        TiffSegmentDecoder.MaxInput(TiffCompression.Deflate, 64, 8, 8).ShouldBe(128 + 64);
        TiffSegmentDecoder.MaxInput(TiffCompression.CcittT6, 8, 8, 8).ShouldBe((8 * (16 + 8)) + 64);
    }

    [Fact]
    public void DeflateWithAPresetDictionary_IsCorruptNotAnIOException()
    {
        // zlib 头里置了 FDICT：.NET 报 ZLibException（一个 IOException），过去会漏成 500。
        var data = Convert.FromBase64String(
            "SUkqABIAAAB4IAAAAAFjAAAABwAAAQQAAQAAAAQAAAABAQQAAQAAAAQAAAACAQMAAQAAAAgAAAADAQMAAQAAAAgAAAAGAQMAAQAAAAEAAAARAQQAAQAAAAgAAAAXAQQAAQAAAAkAAAAAAAAA");

        ShouldBeCorrupt(data).Message.ShouldContain("Deflate");
        Should.Throw<InvalidImageContentException>(() => ImageCodec.Decode(data));
    }

    [Theory]
    [InlineData(6324, 12647, 8, 16, 2u, "planar, 8 x 16-bit samples: 2.5 GB of tile buffers")]
    [InlineData(6324, 12647, 4, 8, 1u, "contiguous, 4 x 8-bit samples: 640 MB")]
    [InlineData(1, 2048, 8, 16, 2u, "1x1 image, planar 8 x 16-bit: 64 MB")]
    public void WorkingMemoryOutOfProportionToTheImage_IsRejectedBeforeAllocating(int size, int tile, int samples, int bits, uint planar, string shape)
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[2]);
        builder.Long(TiffTag.ImageWidth, (uint)size).Long(TiffTag.ImageLength, (uint)size)
            .Short(TiffTag.BitsPerSample, Enumerable.Repeat((uint)bits, samples).ToArray())
            .Short(TiffTag.SamplesPerPixel, (uint)samples).Short(TiffTag.Photometric, 2).Short(TiffTag.PlanarConfiguration, planar)
            .Long(TiffTag.TileWidth, (uint)tile).Long(TiffTag.TileLength, (uint)tile)
            .Long(TiffTag.TileOffsets, Enumerable.Repeat(offset, (int)planar == 2 ? samples : 1).ToArray())
            .Long(TiffTag.TileByteCounts, Enumerable.Repeat(1u, (int)planar == 2 ? samples : 1).ToArray());
        var data = builder.Build();

        var before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Decode(data, ImageDecodeOptions.Default, CancellationToken.None), shape);
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1_000_000, shape);

        ex.Message.ShouldContain("working memory");
    }

    [Fact]
    public void LargeTilesOnALargeEnoughImage_StillDecode()
    {
        // 对照：一个 1024×1024、16 位 RGBA 的分块（8 MiB）在 32 MiB 的下限之内，哪怕图像只有 100×100。
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[2]);
        builder.Long(TiffTag.ImageWidth, 100).Long(TiffTag.ImageLength, 100).Short(TiffTag.BitsPerSample, 16, 16, 16, 16)
            .Short(TiffTag.SamplesPerPixel, 4).Short(TiffTag.Photometric, 2).Short(TiffTag.ExtraSamples, 2)
            .Long(TiffTag.TileWidth, 1024).Long(TiffTag.TileLength, 1024)
            .Long(TiffTag.TileOffsets, offset).Long(TiffTag.TileByteCounts, 2);

        var image = TiffDecoder.Instance.Decode(builder.Build(), Options, CancellationToken.None);

        image.Width.ShouldBe(100);
    }

    [Fact]
    public void OnePixelTiles_AreRejectedAsTooManySegments()
    {
        // 300×300 的图用 1×1 的分块：九万个分块，每个都有固定开销；最小的合法分块是 16×16。
        const int size = 300;
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[2]);
        builder.Long(TiffTag.ImageWidth, size).Long(TiffTag.ImageLength, size).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Photometric, BlackIsZero).Long(TiffTag.TileWidth, 1).Long(TiffTag.TileLength, 1)
            .Long(TiffTag.TileOffsets, Enumerable.Repeat(offset, size * size).ToArray())
            .Long(TiffTag.TileByteCounts, Enumerable.Repeat(1u, size * size).ToArray());

        Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Identify(builder.Build(), Options)).Message.ShouldContain("90000 tiles");
    }

    [Fact]
    public void OneStripPerRow_IsAcceptedUpToTheAllowance()
    {
        // 对照：一行一个条带（传真件常见），65536 行以内不论多窄都接受。
        const int rows = 4096;
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[1]);
        builder.Long(TiffTag.ImageWidth, 1).Long(TiffTag.ImageLength, rows).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Photometric, BlackIsZero).Long(TiffTag.RowsPerStrip, 1)
            .Long(TiffTag.StripOffsets, Enumerable.Repeat(offset, rows).ToArray())
            .Long(TiffTag.StripByteCounts, Enumerable.Repeat(1u, rows).ToArray());

        TiffDecoder.Instance.Decode(builder.Build(), Options, CancellationToken.None).Height.ShouldBe(rows);
    }

    [Theory]
    [InlineData(8192, true)]
    [InlineData(8193, false)]
    public void StripsOfAllPlanes_CountTowardsOneAllowance(int rows, bool accepted)
    {
        // 分平面、8 个样本、一行一个条带：条带数是行数的 8 倍。下限若按每个平面算，1×65536 的图可以有 52 万个条带，
        // 全部指向同一段数据，每个条带都要初始化一次解压器。现在 65536 是各平面合计：8 × 8192 正好在内，8 × 8193 超出。
        const int samples = 8;
        var strips = rows * samples;
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[1]);
        builder.Long(TiffTag.ImageWidth, 1).Long(TiffTag.ImageLength, (uint)rows)
            .Short(TiffTag.BitsPerSample, Enumerable.Repeat(8u, samples).ToArray()).Short(TiffTag.SamplesPerPixel, samples)
            .Short(TiffTag.Photometric, 2).Short(TiffTag.ExtraSamples, Enumerable.Repeat(0u, samples - 3).ToArray())
            .Short(TiffTag.PlanarConfiguration, 2).Long(TiffTag.RowsPerStrip, 1)
            .Long(TiffTag.StripOffsets, Enumerable.Repeat(offset, strips).ToArray())
            .Long(TiffTag.StripByteCounts, Enumerable.Repeat(1u, strips).ToArray());
        var data = builder.Build();

        if (accepted)
        {
            TiffDecoder.Instance.Decode(data, Options, CancellationToken.None).Height.ShouldBe(rows);
        }
        else
        {
            Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Identify(data, Options)).Message.ShouldContain($"{strips} strips");
        }
    }

    [Fact]
    public void LongSegments_CheckCancellationWhileDecompressing()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var output = new byte[1 << 20];

        // 一个条带内部也检查取消：LZW 与 PackBits 每六万多个码一次，Deflate 每读一块一次。
        var lzw = LzwLiterals(100_000);
        Should.Throw<OperationCanceledException>(() => new TiffLzwDecoder().Decode(lzw, output, cancellation.Token));

        var packBits = Enumerable.Repeat((byte)0x80, 1 << 17).ToArray();
        Should.Throw<OperationCanceledException>(() => TiffPackBits.Decode(packBits, output, cancellation.Token));

        var deflate = Deflate(new byte[1 << 20]);
        Should.Throw<OperationCanceledException>(() => TiffDeflate.Decode(deflate, 0, deflate.Length, output, cancellation.Token));
    }

    // ---- 并发与取消 -----------------------------------------------------------------------------------

    [Fact]
    public void CancelledToken_StopsTheDecode()
    {
        var data = RasterAssert.ReadAsset($"{AssetDirectory}/bilevel-g4.tif");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => TiffDecoder.Instance.Decode(data, Options, cancellation.Token));
    }

    [Fact]
    public void ConcurrentDecodesOfTheSharedInstance_AreIndependent()
    {
        string[] fixtures = ["bilevel-g4-tiled.tif", "rgb8-lzw-predictor.tif", "bilevel-g3-2d.tif", "rgba16-lzw-predictor-associated-msb.tif"];
        var inputs = fixtures.Select(f => RasterAssert.ReadAsset($"{AssetDirectory}/{f}")).ToArray();
        var expected = inputs.Select(d => TiffDecoder.Instance.Decode(d, Options, CancellationToken.None).GetPixelSpan().ToArray()).ToArray();

        Parallel.For(0, 64, i =>
        {
            var k = i % inputs.Length;
            var actual = TiffDecoder.Instance.Decode(inputs[k], Options, CancellationToken.None).GetPixelSpan().ToArray();
            actual.ShouldBe(expected[k]);
        });
    }

    // ---- 构造工具 -------------------------------------------------------------------------------------

    /// <summary>解码时判为损坏（压缩数据或条带范围的问题，只读文件头的 Identify 看不到）。</summary>
    private static InvalidImageContentException ShouldBeCorrupt(byte[] data) =>
        Should.Throw<InvalidImageContentException>(() => TiffDecoder.Instance.Decode(data, Options, CancellationToken.None));

    /// <summary>文件头或 IFD 本身就损坏：Identify 与 Decode 都拒绝。</summary>
    private static InvalidImageContentException ShouldHaveCorruptHeader(byte[] data)
    {
        Should.Throw<InvalidImageContentException>(() => TiffDecoder.Instance.Identify(data, Options));
        return ShouldBeCorrupt(data);
    }

    private static UnknownImageFormatException ShouldBeUnsupported(byte[] data) =>
        Should.Throw<UnknownImageFormatException>(() => TiffDecoder.Instance.Decode(data, Options, CancellationToken.None));

    /// <summary>一张不压缩的 8 位灰度图；可以替换 StripOffsets（个数、偏移）或 StripByteCounts。</summary>
    private static TiffBuilder Gray8(int width, int height, (uint Count, uint Offset)? offsetsOverride = null, uint? byteCountOverride = null)
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(new byte[width * height]);
        builder.Long(TiffTag.ImageWidth, (uint)width).Long(TiffTag.ImageLength, (uint)height).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Compression, CompressionNone).Short(TiffTag.Photometric, BlackIsZero)
            .Long(TiffTag.StripByteCounts, byteCountOverride ?? (uint)(width * height));

        if (offsetsOverride is { } raw)
        {
            builder.Raw(TiffTag.StripOffsets, 4, raw.Count, raw.Offset);
        }
        else
        {
            builder.Long(TiffTag.StripOffsets, offset);
        }

        return builder;
    }

    private static byte[] Gray8Compressed(int width, int height, ushort compression, byte[] stream)
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(stream);
        builder.Long(TiffTag.ImageWidth, (uint)width).Long(TiffTag.ImageLength, (uint)height).Short(TiffTag.BitsPerSample, 8)
            .Short(TiffTag.Compression, compression).Short(TiffTag.Photometric, BlackIsZero)
            .Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, (uint)stream.Length);
        return builder.Build();
    }

    /// <summary>白为 0 的二值图，一个条带。</summary>
    private static byte[] Bilevel(int width, int height, ushort compression, byte[] stream)
    {
        var builder = new TiffBuilder();
        var offset = builder.Append(stream);
        builder.Long(TiffTag.ImageWidth, (uint)width).Long(TiffTag.ImageLength, (uint)height)
            .Short(TiffTag.Compression, compression).Short(TiffTag.Photometric, WhiteIsZero)
            .Long(TiffTag.StripOffsets, offset).Long(TiffTag.StripByteCounts, (uint)stream.Length);
        return builder.Build();
    }

    /// <summary>白为 0 的分块二值图，所有分块共用同一段码流。</summary>
    private static byte[] TiledBilevel(int width, int height, int tileWidth, int tileLength, ushort compression, byte[] stream)
    {
        var tiles = ((width + tileWidth - 1) / tileWidth) * ((height + tileLength - 1) / tileLength);
        var builder = new TiffBuilder();
        var offset = builder.Append(stream);
        builder.Long(TiffTag.ImageWidth, (uint)width).Long(TiffTag.ImageLength, (uint)height)
            .Short(TiffTag.Compression, compression).Short(TiffTag.Photometric, WhiteIsZero)
            .Long(TiffTag.TileWidth, (uint)tileWidth).Long(TiffTag.TileLength, (uint)tileLength)
            .Long(TiffTag.TileOffsets, Enumerable.Repeat(offset, tiles).ToArray())
            .Long(TiffTag.TileByteCounts, Enumerable.Repeat((uint)stream.Length, tiles).ToArray());
        return builder.Build();
    }

    /// <summary>
    /// 一行传真数据：改进霍夫曼直接是游程码；T.4（一维）前面加 EOL；T.6 前面加水平模式码，
    /// 并在 <paramref name="codes"/> 只有一个游程时补上黑色 0 游程。
    /// </summary>
    private static byte[] CcittRow(ushort compression, params string[] codes) => compression switch
    {
        CompressionMh => Ccitt(codes),
        CompressionT4 => Ccitt([Eol, .. codes]),
        _ => Ccitt([ModeHorizontal, .. codes, Black0])
    };

    private static byte[] Ccitt(params string[] codes)
    {
        var writer = new MsbBitWriter();
        foreach (var code in codes)
        {
            writer.Bits(code);
        }

        return writer.ToArray();
    }

    /// <summary>重叠条带测试共用的那一段数据：每种压缩方式各挑一条不产出像素的路径。</summary>
    private static byte[] SharedPayload(ushort compression, int length)
    {
        switch (compression)
        {
            case CompressionT4:
                return Enumerable.Repeat((byte)0xFF, length).ToArray();
            case CompressionT6:
                return Repeat("010", length);
            case CompressionMh:
                return Repeat(White0 + Black0, length);
            case CompressionLzw:
                return Repeat("100000000", length);
            case CompressionPackBits:
                return Enumerable.Repeat((byte)0x80, length).ToArray();
            case CompressionDeflate:
                {
                    var stream = Deflate(new byte[8]);
                    return [.. stream, .. new byte[length - stream.Length]];
                }

            default:
                return new byte[length];
        }
    }

    /// <summary>把一个码字重复到恰好 <paramref name="length"/> 字节。</summary>
    private static byte[] Repeat(string code, int length)
    {
        var writer = new MsbBitWriter();
        for (var i = 0; i < length * 8 / code.Length; i++)
        {
            writer.Bits(code);
        }

        var bytes = writer.ToArray();
        return bytes.Length >= length ? bytes[..length] : [.. bytes, .. new byte[length - bytes.Length]];
    }

    private static byte[] Deflate(byte[] raw)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Fastest))
        {
            zlib.Write(raw);
        }

        return buffer.ToArray();
    }

    /// <summary>清表码之后 <paramref name="count"/> 个字面码 0：每个码只产出一个字节。</summary>
    private static byte[] LzwLiterals(int count)
    {
        var writer = new MsbBitWriter().Value(256, 9);
        var width = 9;
        var next = 258;
        for (var i = 0; i < count; i++)
        {
            writer.Value(0, width);
            if (i > 0 && next < 4096)
            {
                next++;
                if (next >= (1 << width) - 1 && width < 12)
                {
                    width++;
                }
            }
        }

        return writer.ToArray();
    }

    /// <summary>
    /// 一个高位在前、TIFF「提前加宽」的 LZW 码流：清表、字面码 0，然后一直发 KwKwK 码直到字典将满，重复若干轮。
    /// </summary>
    private static byte[] LzwBomb(int rounds)
    {
        const int clear = 256;
        const int end = 257;
        var writer = new MsbBitWriter();
        var width = 9;

        for (var round = 0; round < rounds; round++)
        {
            writer.Value(clear, width);
            width = 9;
            var next = 258;
            writer.Value(0, width);
            while (next < 4094)
            {
                writer.Value(next, width);
                next++;
                if (next >= (1 << width) - 1 && width < 12)
                {
                    width++;
                }
            }
        }

        writer.Value(end, width);
        return writer.ToArray();
    }
}
