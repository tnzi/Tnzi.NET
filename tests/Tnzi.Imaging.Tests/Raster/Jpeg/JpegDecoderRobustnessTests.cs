using System.Diagnostics;
using Tnzi.Imaging.Raster.Codecs.Jpeg;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// JPEG 解码器面对畸形输入的回归测试：每一条对应一个被堵上的攻击面或一个明确的容错口径。
/// </summary>
public class JpegDecoderRobustnessTests
{
    private static readonly ImageDecodeOptions Options = ImageDecodeOptions.Default;

    private static RasterImage Decode(byte[] data, ImageDecodeOptions? options = null) =>
        JpegDecoder.Instance.Decode(data, options ?? Options, CancellationToken.None);

    // ---- 尺寸与内存 ----

    [Fact]
    public void HugeFrameInATinyFile_IsRejectedBeforeAnyLargeAllocation()
    {
        byte[] data =
        [
            0xFF, 0xD8,
            .. JpegTestData.UnitQuantizationTable(),
            .. JpegTestData.GrayFrame(0xC0, 65535, 65535),
            .. JpegTestData.SingleSymbolHuffmanTable(0, 0),
            .. JpegTestData.SingleSymbolHuffmanTable(1, 0),
            .. JpegTestData.GrayScan(0, 63, 0, 0),
            0x00, 0x00, 0x00, 0x00, 0xFF, 0xD9,
        ];

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(data));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // 4 GB 的样本平面一个字节都没有分配：整个过程只有解析用的小对象
        allocated.ShouldBeLessThan(1_000_000);
    }

    [Fact]
    public void HugeFrame_IdentifyStillReportsTheDeclaredSize()
    {
        byte[] data = [0xFF, 0xD8, .. JpegTestData.GrayFrame(0xC0, 65535, 65535), 0xFF, 0xD9];

        var info = JpegDecoder.Instance.Identify(data, Options);

        info.Width.ShouldBe(65535);
        info.Height.ShouldBe(65535);
    }

    [Fact]
    public void ExtremeAspectRatioWithLargeSamplingFactors_IsRejectedByTheWorkingSetCheck()
    {
        // 1 × 65535 只有 65535 个像素，在 10 万的上限之内；但四个 4×4 采样的分量每个都按 32 像素宽的 MCU 补齐，
        // 合计 800 多万个样本，渐进模式还要再加两倍的系数
        byte[] frame = [8, 0xFF, 0xFF, 0x00, 0x01, 4, 1, 0x44, 0, 2, 0x44, 0, 3, 0x44, 0, 4, 0x44, 0];
        byte[] data = [0xFF, 0xD8, .. JpegTestData.Segment(0xC2, frame), 0xFF, 0xD9];

        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(data, new ImageDecodeOptions { MaxPixels = 100_000 }));
    }

    // ---- Huffman 表 ----

    [Fact]
    public void HuffmanTableWhoseCountsExceed256_IsRejected()
    {
        var payload = new byte[1 + 16 + 272];
        payload.AsSpan(1, 16).Fill(17);
        byte[] data = [0xFF, 0xD8, .. JpegTestData.Segment(0xC4, payload), 0xFF, 0xD9];

        Should.Throw<InvalidImageContentException>(() => Decode(data)).Message.ShouldContain("256");
    }

    [Theory]
    [InlineData(3)] // 三个 1 位码字：放不进 1 位
    [InlineData(2)] // 两个 1 位码字：第二个是全 1 的保留码字
    public void HuffmanTableThatIsNotAPrefixCode_IsRejectedWhenAScanUsesIt(int oneBitCodes)
    {
        var payload = new byte[1 + 16 + oneBitCodes];
        payload[0] = 0x10; // AC 表 0：基线样本的亮度扫描用它
        payload[1] = (byte)oneBitCodes;

        var data = BeforeFirstScan("baseline-420.jpg", JpegTestData.Segment(0xC4, payload));

        Should.Throw<InvalidImageContentException>(() => Decode(data)).Message.ShouldContain("prefix code");
    }

    [Fact]
    public void DcHuffmanTableWithAnOversizedSymbol_IsRejectedWhenAScanUsesIt()
    {
        var data = BeforeFirstScan("baseline-420.jpg", JpegTestData.SingleSymbolHuffmanTable(0, 16));

        Should.Throw<InvalidImageContentException>(() => Decode(data)).Message.ShouldContain("DC");
    }

    [Fact]
    public void InvalidHuffmanTableThatNoScanUses_IsIgnored()
    {
        // 表只在扫描用到时才建：没人用的坏表（这里是 AC 表 3）不影响解码，也不花建查找表的代价
        var payload = new byte[1 + 16 + 3];
        payload[0] = 0x13;
        payload[1] = 3;
        var data = BeforeFirstScan("baseline-420.jpg", JpegTestData.Segment(0xC4, payload));

        RasterAssert.EqualsReference(Decode(data), ToRgba(Decode(JpegTestData.Asset("baseline-420.jpg"))), 61, 45);
    }

    [Fact]
    public void HuffmanTableSpam_IsCheapToSkip()
    {
        // 几万个 DHT 段（每个都定义同一张表）：只记位置，最后生效的那张在扫描开始时建一次
        var table = JpegTestData.SingleSymbolHuffmanTable(1, 0x00);
        var spam = new byte[table.Length * 50_000];
        for (var i = 0; i < 50_000; i++)
        {
            table.CopyTo(spam, i * table.Length);
        }

        var data = JpegTestData.Insert(JpegTestData.Asset("baseline-420.jpg"), 2, spam);

        var before = GC.GetAllocatedBytesForCurrentThread();
        JpegDecoder.Instance.Identify(data, Options).Width.ShouldBe(61);
        Decode(data).Width.ShouldBe(61);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // 输出图 11 KB 加少量解析对象；逐段建表的话是 5 万 × 1 KB 多
        allocated.ShouldBeLessThan(2_000_000);
    }

    /// <summary>在样本的第一个 SOS 之前插入一段。</summary>
    private static byte[] BeforeFirstScan(string sample, byte[] segment)
    {
        var data = JpegTestData.Asset(sample);
        return JpegTestData.Insert(data, JpegTestData.FindHeaderMarker(data, 0xDA), segment);
    }

    [Fact]
    public void ScanUsingAnUndefinedHuffmanTable_IsRejected()
    {
        var original = JpegTestData.Asset("baseline-420.jpg");
        var data = original;
        for (var dht = JpegTestData.FindHeaderMarker(data, 0xC4); dht >= 0; dht = JpegTestData.FindHeaderMarker(data, 0xC4))
        {
            data = JpegTestData.RemoveSegment(data, dht);
        }

        Should.Throw<InvalidImageContentException>(() => Decode(data)).Message.ShouldContain("Huffman table");
    }

    [Fact]
    public void ComponentUsingAnUndefinedQuantizationTable_IsRejected()
    {
        var data = JpegTestData.Asset("baseline-420.jpg");
        for (var dqt = JpegTestData.FindHeaderMarker(data, 0xDB); dqt >= 0; dqt = JpegTestData.FindHeaderMarker(data, 0xDB))
        {
            data = JpegTestData.RemoveSegment(data, dqt);
        }

        Should.Throw<InvalidImageContentException>(() => Decode(data)).Message.ShouldContain("quantization table");
    }

    // ---- Exif ----

    [Fact]
    public void ExifIfdWhoseEntryCountRunsPastTheSegment_ReadsOnlyTheEntriesThatAreThere()
    {
        // IFD 声明 65535 个条目，段里只放得下一个（方向 6）：读到段尾为止，不越界也不空转
        byte[] tiff = [(byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 0xFF, 0xFF, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0];
        var data = WithExif(tiff);

        var image = Decode(data);
        var info = JpegDecoder.Instance.Identify(data, Options);

        image.Width.ShouldBe(16);
        image.Height.ShouldBe(24);
        info.Width.ShouldBe(16);
    }

    [Theory]
    [InlineData(0x0000FFF0u)] // 落在段外
    [InlineData(0xFFFFFFFFu)] // 接近 2^32：按 32 位有符号数比较会变成负数
    [InlineData(0x00000002u)] // 落在 TIFF 头里
    public void ExifIfdOffsetOutsideTheSegment_IsIgnored(uint offset)
    {
        byte[] tiff = [(byte)'M', (byte)'M', 0, 42, (byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0];

        var image = Decode(WithExif(tiff));

        image.Width.ShouldBe(24);
        image.Height.ShouldBe(16);
    }

    [Fact]
    public void ExifOrientationOutOfRange_IsIgnored()
    {
        byte[] tiff = [(byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 9, 0, 0, 0];

        Decode(WithExif(tiff)).Width.ShouldBe(24);
    }

    [Fact]
    public void ExifAfterTheFirstScanHeader_IsIgnoredByIdentifyAndDecodeAlike()
    {
        // 第一个扫描头是被忽略的 AC 扫描（DC 还没解过），其后才出现方向 6 的 Exif。
        // 识别在第一个扫描头处停下、看不到它；解码要是照用，两者报出的尺寸就对不上
        var data = JpegTestData.Asset("progressive-420.jpg");
        byte[] tiff = [(byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0];
        byte[] inserted =
        [
            .. JpegTestData.Segment(0xC4, [0x13, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x00]),
            .. JpegTestData.Segment(0xDA, 1, 1, 0x03, 1, 5, 0),
            .. JpegTestData.Segment(0xE1, [.. "Exif\0\0"u8, .. tiff]),
        ];
        var patched = JpegTestData.Insert(data, JpegTestData.FindHeaderMarker(data, 0xDA), inserted);

        var info = JpegDecoder.Instance.Identify(patched, Options);
        var image = Decode(patched);

        info.Width.ShouldBe(61);
        image.Width.ShouldBe(info.Width);
        image.Height.ShouldBe(info.Height);
    }

    // ---- 颜色空间标记 ----

    /// <summary>JFIF 的 APP0 段（版本 1.01，无缩略图）。</summary>
    private static byte[] JfifSegment => JpegTestData.Segment(0xE0, [.. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0]);

    /// <summary>Adobe 的 APP14 段，颜色变换为 <paramref name="transform"/>。</summary>
    private static byte[] AdobeSegment(byte transform) => JpegTestData.Segment(0xEE, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0, transform]);

    [Theory]
    [InlineData("rgb-ids.jpg", -1)] // 无标记、按分量标识符是 RGB；后来的 JFIF 会把它变成 YCbCr
    [InlineData("rgb-ids.jpg", 1)] // 后来的 Adobe 变换 1 会把它变成 YCbCr
    [InlineData("rgb-adobe.jpg", -1)] // Adobe 变换 0 是 RGB；后来的 JFIF 优先级更高
    [InlineData("cmyk.jpg", 2)] // Adobe 变换 0 是 CMYK；后来的变换 2 会把它变成 YCCK
    public void ColorSpaceMarkersAfterTheFirstScanHeader_AreIgnored(string sample, int adobeTransform)
    {
        // 浏览器（libjpeg-turbo）在读到第一个扫描头时就定下颜色空间，之后的 APP0 / APP14 不再起作用。
        // 照用的话，同一个文件在服务端解出来的颜色与用户在页面上看到的不一样。
        var original = JpegTestData.Asset(sample);
        var marker = adobeTransform < 0 ? JfifSegment : AdobeSegment((byte)adobeTransform);
        var expected = Decode(original).GetPixelSpan().ToArray();

        // 对照：同一段放在第一个扫描头之前确实会改变颜色，否则这条测试证明不了任何事。
        Decode(BeforeFirstScan(sample, marker)).GetPixelSpan().ToArray().ShouldNotBe(expected);

        var afterScan = JpegTestData.Insert(original, original.Length - 2, marker);
        Decode(afterScan).GetPixelSpan().ToArray().ShouldBe(expected);
    }

    /// <summary>24×16 的样本，原有的 Exif 段换成 <paramref name="tiff"/>。</summary>
    private static byte[] WithExif(byte[] tiff)
    {
        var source = JpegTestData.Asset("orientation-1.jpg");
        var withoutExif = JpegTestData.RemoveSegment(source, JpegTestData.FindHeaderMarker(source, 0xE1));
        return JpegTestData.Insert(withoutExif, 2, JpegTestData.Segment(0xE1, [.. "Exif\0\0"u8, .. tiff]));
    }

    // ---- 帧头 ----

    [Theory]
    [InlineData(0x02)] // H = 0
    [InlineData(0x20)] // V = 0
    [InlineData(0x52)] // H = 5
    [InlineData(0x25)] // V = 5
    public void SamplingFactorsOutsideOneToFour_AreRejected(byte sampling)
    {
        var data = JpegTestData.Asset("baseline-420.jpg");
        var sof = JpegTestData.FindHeaderMarker(data, 0xC0);

        Should.Throw<InvalidImageContentException>(() => Decode(JpegTestData.Patch(data, sof + 11, sampling))).Message.ShouldContain("sampling factors");
    }

    [Theory]
    [InlineData(0xC3, "Lossless")]
    [InlineData(0xC5, "Hierarchical")]
    [InlineData(0xC7, "Hierarchical")]
    [InlineData(0xC9, "Arithmetic")]
    [InlineData(0xCA, "Arithmetic")]
    [InlineData(0xCF, "Arithmetic")]
    public void UnsupportedCodingProcesses_AreUnknownFormats(byte marker, string expected)
    {
        var data = JpegTestData.Asset("baseline-420.jpg");
        var sof = JpegTestData.FindHeaderMarker(data, 0xC0);
        var patched = JpegTestData.Patch(data, sof + 1, marker);

        Should.Throw<UnknownImageFormatException>(() => Decode(patched)).Message.ShouldContain(expected);
        Should.Throw<UnknownImageFormatException>(() => JpegDecoder.Instance.Identify(patched, Options));
    }

    [Fact]
    public void TwelveBitPrecision_IsAnUnknownFormat()
    {
        var data = JpegTestData.Asset("baseline-420.jpg");
        var sof = JpegTestData.FindHeaderMarker(data, 0xC0);

        Should.Throw<UnknownImageFormatException>(() => Decode(JpegTestData.Patch(data, sof + 4, 12))).Message.ShouldContain("12-bit");
    }

    [Fact]
    public void HeightDeferredToADnlSegment_IsAnUnknownFormat()
    {
        byte[] data = [0xFF, 0xD8, .. JpegTestData.GrayFrame(0xC0, 16, 0), 0xFF, 0xD9];

        Should.Throw<UnknownImageFormatException>(() => Decode(data));
    }

    [Fact]
    public void TwoComponentFrame_IsAnUnknownFormat()
    {
        byte[] frame = [8, 0, 8, 0, 8, 2, 1, 0x11, 0, 2, 0x11, 0];

        Should.Throw<UnknownImageFormatException>(() => Decode([0xFF, 0xD8, .. JpegTestData.Segment(0xC0, frame), 0xFF, 0xD9]));
    }

    [Fact]
    public void TwoFrameHeadersBeforeAnyScan_AreRejected()
    {
        var frame = JpegTestData.GrayFrame(0xC0, 8, 8);

        Should.Throw<InvalidImageContentException>(() => Decode([0xFF, 0xD8, .. frame, .. frame, 0xFF, 0xD9]));
    }

    [Fact]
    public void MissingFrameHeader_IsCorrupt()
    {
        Should.Throw<InvalidImageContentException>(() => Decode([0xFF, 0xD8, 0xFF, 0xD9]));
        Should.Throw<InvalidImageContentException>(() => JpegDecoder.Instance.Identify([0xFF, 0xD8, 0xFF, 0xD9], Options));
    }

    [Fact]
    public void FrameWithoutAnyScan_IsCorrupt()
    {
        var data = JpegTestData.Asset("baseline-420.jpg");
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);
        byte[] headerOnly = [.. data.AsSpan(0, sos), 0xFF, 0xD9];

        Should.Throw<InvalidImageContentException>(() => Decode(headerOnly)).Message.ShouldContain("no scan");
        JpegDecoder.Instance.Identify(headerOnly, Options).Width.ShouldBe(61);
    }

    [Fact]
    public void ScanBeforeTheFrameHeader_IsCorrupt()
    {
        byte[] data = [0xFF, 0xD8, .. JpegTestData.GrayScan(0, 63, 0, 0), 0x00, 0xFF, 0xD9];

        Should.Throw<InvalidImageContentException>(() => Decode(data));
    }

    [Fact]
    public void NotAJpeg_IsAnUnknownFormat()
    {
        Should.Throw<UnknownImageFormatException>(() => Decode([0x89, 0x50, 0x4E, 0x47]));
        Should.Throw<UnknownImageFormatException>(() => Decode([]));
        JpegDecoder.Instance.IsMatch([0xFF, 0xD8]).ShouldBeFalse();
    }

    [Fact]
    public void RestartSegmentWithTheWrongLength_IsRejected()
    {
        var data = JpegTestData.Asset("baseline-420.jpg");

        var patched = JpegTestData.Insert(data, 2, JpegTestData.Segment(0xDD, 0, 1, 0));

        Should.Throw<InvalidImageContentException>(() => Decode(patched));
    }

    // ---- 扫描头 ----

    [Fact]
    public void ScanReferencingAComponentTheFrameDoesNotHave_IsRejected()
    {
        var data = JpegTestData.Asset("baseline-420.jpg");
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);

        Should.Throw<InvalidImageContentException>(() => Decode(JpegTestData.Patch(data, sos + 5, 9))).Message.ShouldContain("component 9");
    }

    [Fact]
    public void ScanListingTheSameComponentTwice_IsRejected()
    {
        var data = JpegTestData.Asset("baseline-444.jpg");
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);

        // 第二个分量的标识符改成第一个的
        Should.Throw<InvalidImageContentException>(() => Decode(JpegTestData.Patch(data, sos + 7, data[sos + 5]))).Message.ShouldContain("twice");
    }

    [Fact]
    public void ProgressiveScanWithInvalidSpectralParameters_IsRejected()
    {
        var data = JpegTestData.Asset("progressive-420.jpg");
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);
        var se = sos + 4 + (2 * data[sos + 4]) + 2; // Ns 之后是 Ns 对 (Cs, Td/Ta)，然后 Ss、Se

        // DC 扫描（Ss = 0）的 Se 必须是 0
        Should.Throw<InvalidImageContentException>(() => Decode(JpegTestData.Patch(data, se, 5))).Message.ShouldContain("progressive");
    }

    // ---- 熵编码数据 ----

    [Fact]
    public void ProgressiveEobRunLongerThanTheRemainingBlocks_StopsAtTheLastBlock()
    {
        // 16×16 灰度（4 个块）：DC 扫描全 0；AC 首次扫描与细化扫描各用一个 EOB14 符号
        // 声明 32766 / 32767 个块的 EOB 游程，远超剩下的 4 个块
        byte[] eobRun = [0x7F, 0xFF, 0x00];
        byte[] data =
        [
            0xFF, 0xD8,
            .. JpegTestData.UnitQuantizationTable(),
            .. JpegTestData.GrayFrame(0xC2, 16, 16),
            .. JpegTestData.SingleSymbolHuffmanTable(0, 0),
            .. JpegTestData.GrayScan(0, 0, 0, 0), 0x0F,
            .. JpegTestData.SingleSymbolHuffmanTable(1, 0xE0),
            .. JpegTestData.GrayScan(1, 63, 0, 1), .. eobRun,
            .. JpegTestData.GrayScan(1, 63, 1, 0), .. eobRun,
            0xFF, 0xD9,
        ];

        var image = Decode(data);

        image.Width.ShouldBe(16);
        foreach (var pixel in image.GetPixelSpan())
        {
            pixel.ShouldBe(new Rgba32(128, 128, 128));
        }
    }

    [Fact]
    public void EntropyDataThatEndsRightAfterTheScanHeader_DecodesToFlatGray()
    {
        var data = JpegTestData.Asset("baseline-444.jpg");
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);
        var headerEnd = sos + 2 + ((data[sos + 2] << 8) | data[sos + 3]);

        var image = Decode(data.AsSpan(0, headerEnd).ToArray());

        // 数据耗尽的那个 MCU 按补出来的 0 位解码（与 libjpeg 相同），之后的每个 MCU 都是全 0 系数
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = y < 8 ? 8 : 0; x < image.Width; x++)
            {
                image[x, y].ShouldBe(new Rgba32(128, 128, 128));
            }
        }
    }

    [Fact]
    public void EntropyDataThatEndsMidScan_KeepsWhatArrivedAndFillsTheRestWithGray()
    {
        var data = JpegTestData.Asset("baseline-444.jpg");
        var complete = Decode(data);
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);

        // 留下熵编码数据的前一半，不带 EOI
        var cut = sos + ((data.Length - sos) / 2);
        var image = Decode(data.AsSpan(0, cut).ToArray());

        image[0, 0].ShouldBe(complete[0, 0]);
        image[60, 44].ShouldBe(new Rgba32(128, 128, 128));
    }

    [Fact]
    public void MarkerInTheMiddleOfEntropyData_EndsTheScanThere()
    {
        var data = JpegTestData.Asset("baseline-444.jpg");
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);
        var middle = sos + ((data.Length - sos) / 2);

        // 熵编码数据中间出现 EOI：之前的照常解出，之后按全 0 系数
        var image = Decode(JpegTestData.Insert(data, middle, [0xFF, 0xD9]));

        image[60, 44].ShouldBe(new Rgba32(128, 128, 128));
    }

    // ---- 重启间隔 ----

    // restart-mcus.jpg：61×45、4:4:4（MCU 8×8，每行 8 个、共 6 行），每 3 个 MCU 一个重启间隔，
    // 间隔 k 覆盖 MCU 3k..3k+2，它之后是 RST(k mod 8)

    [Fact]
    public void MissingRestartMarker_LosesOnlyTheIntervalAfterIt()
    {
        var data = JpegTestData.Asset("restart-mcus.jpg");
        var complete = Decode(data);
        var rst4 = RestartMarker(data, 4);

        var image = Decode([.. data.AsSpan(0, rst4), .. data.AsSpan(rst4 + 2)]);

        // 间隔 5（MCU 15-17）的数据被当成了「找重启标记时跳过的字节」：这一段是中灰，其余与完整文件逐像素相同
        AssertMcus(image, complete, mcu => mcu is >= 15 and <= 17 ? new Rgba32(128, 128, 128) : null);
    }

    [Fact]
    public void GarbageInsideOneInterval_DoesNotSpreadPastTheNextRestartMarker()
    {
        var data = (byte[])JpegTestData.Asset("restart-mcus.jpg").Clone();
        var rst4 = RestartMarker(data, 4);
        var rst5 = RestartMarker(data, 5);
        var complete = Decode(JpegTestData.Asset("restart-mcus.jpg"));

        for (var i = rst4 + 2; i < rst5; i++)
        {
            data[i] = 0x5A;
        }

        var image = Decode(data);

        // 间隔 5 解出的是垃圾，但从 RST5 之后重新同步
        AssertMcus(image, complete, _ => null, skip: mcu => mcu is >= 15 and <= 17);
    }

    [Fact]
    public void RestartMarkerOutOfOrder_ResynchronisesAtTheNextExpectedMarker()
    {
        var data = JpegTestData.Asset("restart-mcus.jpg");
        var complete = Decode(data);
        var rst4 = RestartMarker(data, 4);

        // RST4 写成了 RST6：间隔 5、6 没有数据，间隔 7 拿到的是错位的数据，从 RST7 起恢复
        var image = Decode(JpegTestData.Patch(data, rst4 + 1, 0xD6));

        AssertMcus(image, complete, _ => null, skip: mcu => mcu is >= 15 and < 24);
    }

    /// <summary>第 <paramref name="index"/> 个重启标记（0 起）在文件里的位置。</summary>
    private static int RestartMarker(byte[] data, int index)
    {
        var position = JpegTestData.FindHeaderMarker(data, 0xDA);
        for (var i = 0; i <= index; i++)
        {
            position = JpegTestData.FindBytes(data, (byte)(0xD0 + (i % 8)), position + 2);
        }

        return position;
    }

    /// <summary>
    /// 逐个 8×8 的 MCU 比较：<paramref name="expected"/> 给出某个 MCU 应当是的纯色，返回 null 时与完整解码逐像素相同。
    /// </summary>
    private static void AssertMcus(RasterImage actual, RasterImage complete, Func<int, Rgba32?> expected, Func<int, bool>? skip = null)
    {
        for (var y = 0; y < actual.Height; y++)
        {
            for (var x = 0; x < actual.Width; x++)
            {
                var mcu = ((y / 8) * 8) + (x / 8);
                if (skip?.Invoke(mcu) == true)
                {
                    continue;
                }

                var want = expected(mcu) ?? complete[x, y];
                actual[x, y].ShouldBe(want, $"pixel ({x}, {y}) in MCU {mcu}");
            }
        }
    }

    // ---- 工作量 ----

    [Fact]
    public void LegalScanSequenceThatRevisitsEveryBlockHundredsOfTimes_RunsOutOfBudget()
    {
        // 512×512 灰度（4096 个块）：DC 首次扫描（Al=1），然后每个 AC 系数单独一个频带、首次扫描 Al=13 加 13 次细化，
        // 共 882 个合法的 AC 扫描，每个只有一个覆盖全部块的 EOB 游程；最后一个 DC 细化扫描把每个块的 DC 加 1
        // （量化值 64，样本从 128 变成 136）。逐个照做是每个块被走 884 遍；预算用完之后的扫描被跳过，
        // 所以最后那个 DC 细化不会生效。
        var image = Decode(ScanBomb(acCoefficients: 63));

        image[0, 0].ShouldBe(new Rgba32(128, 128, 128));
        image[511, 511].ShouldBe(new Rgba32(128, 128, 128));
    }

    [Fact]
    public void ScanSequenceWithinBudget_IsDecodedCompletely()
    {
        // 对照：同样的结构只细化两个 AC 系数（30 个扫描），最后的 DC 细化照常生效
        var image = Decode(ScanBomb(acCoefficients: 2));

        image[0, 0].ShouldBe(new Rgba32(136, 136, 136));
        image[511, 511].ShouldBe(new Rgba32(136, 136, 136));
    }

    [Theory]
    [InlineData(999, true)]
    [InlineData(1000, false)]
    public void ScanHeadersPastTheCap_AreTreatedAsTheEndOfTheFile(int ignoredScans, bool decoded)
    {
        // 渐进灰度 8×8：先是若干个被忽略的 AC 扫描（DC 还没解过，按渐进规则跳过），最后才是唯一的 DC 扫描。
        // 扫描头最多读 1000 个：DC 是第 1000 个时照常解出，是第 1001 个时它已经不被读到，文件没有任何扫描、按损坏拒绝。
        // 没有这个上限，每个十几字节的扫描头都要解析一遍，一个文件可以塞进几十万个。
        var file = new List<byte> { 0xFF, 0xD8 };
        file.AddRange(JpegTestData.UnitQuantizationTable());
        file.AddRange(JpegTestData.GrayFrame(0xC2, 8, 8));
        file.AddRange(JpegTestData.SingleSymbolHuffmanTable(0, 0));
        file.AddRange(JpegTestData.SingleSymbolHuffmanTable(1, 0));
        for (var i = 0; i < ignoredScans; i++)
        {
            file.AddRange(JpegTestData.GrayScan(1, 63, 0, 0));
        }

        file.AddRange(JpegTestData.GrayScan(0, 0, 0, 0));
        file.AddRange([0x00, 0xFF, 0xD9]);
        var data = file.ToArray();

        if (decoded)
        {
            Decode(data).GetPixelSpan().ToArray().ShouldAllBe(p => p == new Rgba32(128, 128, 128));
        }
        else
        {
            Should.Throw<InvalidImageContentException>(() => Decode(data)).Message.ShouldContain("no scan");
        }
    }

    /// <summary>
    /// 一个渐进灰度文件：DC 首次扫描、前 <paramref name="acCoefficients"/> 个 AC 系数各自 14 个扫描（只有 EOB 游程），最后一个 DC 细化扫描。
    /// </summary>
    private static byte[] ScanBomb(int acCoefficients)
    {
        const int size = 512;
        const int blocks = (size / 8) * (size / 8);

        var quantization = new byte[65];
        quantization.AsSpan(1).Fill(1);
        quantization[1] = 64;

        var file = new List<byte> { 0xFF, 0xD8 };
        file.AddRange(JpegTestData.Segment(0xDB, quantization));
        file.AddRange(JpegTestData.GrayFrame(0xC2, size, size));
        file.AddRange(JpegTestData.SingleSymbolHuffmanTable(0, 0));
        file.AddRange(JpegTestData.SingleSymbolHuffmanTable(1, 0xE0));

        // DC 首次扫描：每个块一个 1 位码字（差值 0）
        file.AddRange(JpegTestData.GrayScan(0, 0, 0, 1));
        file.AddRange(new byte[blocks / 8]);

        // EOB14 加 14 个 1：一个游程覆盖 32767 个块，比全部块还多
        byte[] eobRun = [0x7F, 0xFF, 0x00];
        for (var k = 1; k <= acCoefficients; k++)
        {
            file.AddRange(JpegTestData.GrayScan(k, k, 0, 13));
            file.AddRange(eobRun);
            for (var high = 13; high > 0; high--)
            {
                file.AddRange(JpegTestData.GrayScan(k, k, high, high - 1));
                file.AddRange(eobRun);
            }
        }

        // DC 细化：每个块一位 1（数据里的 0xFF 后面补 0x00）
        file.AddRange(JpegTestData.GrayScan(0, 0, 1, 0));
        for (var i = 0; i < blocks / 8; i++)
        {
            file.Add(0xFF);
            file.Add(0x00);
        }

        file.AddRange([0xFF, 0xD9]);
        return [.. file];
    }

    [Fact]
    public void RepeatedProgressiveScans_AreIgnoredSoTheWorkStaysBounded()
    {
        var data = JpegTestData.Asset("progressive-420.jpg");
        var complete = Decode(data);

        // 把最后一个扫描（AC 细化）重复 3000 次：每一份都是一个不推进逐次逼近的扫描，应当整个跳过
        var lastSos = JpegTestData.FindBytes(data, 0xDA);
        for (var next = lastSos; next >= 0; next = JpegTestData.FindBytes(data, 0xDA, next + 2))
        {
            lastSos = next;
        }

        var eoi = JpegTestData.FindBytes(data, 0xD9, lastSos);
        var scan = data.AsSpan(lastSos, eoi - lastSos).ToArray();
        var repeated = new List<byte>(data.AsSpan(0, eoi).ToArray());
        for (var i = 0; i < 3000; i++)
        {
            repeated.AddRange(scan);
        }

        repeated.AddRange([0xFF, 0xD9]);

        var watch = Stopwatch.StartNew();
        var image = Decode([.. repeated]);
        watch.Stop();

        RasterAssert.EqualsReference(image, ToRgba(complete), complete.Width, complete.Height);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void RepeatedSequentialScan_IsIgnored()
    {
        var data = JpegTestData.Asset("baseline-444.jpg");
        var complete = Decode(data);
        var sos = JpegTestData.FindHeaderMarker(data, 0xDA);
        var eoi = data.Length - 2;

        // 第二个扫描内容全是垃圾，如果被解码会覆盖第一个扫描的结果
        var junk = Enumerable.Repeat((byte)0x3C, 200).ToArray();
        byte[] second = [.. data.AsSpan(sos, 2 + ((data[sos + 2] << 8) | data[sos + 3])), .. junk];
        var image = Decode(JpegTestData.Insert(data, eoi, second));

        RasterAssert.EqualsReference(image, ToRgba(complete), complete.Width, complete.Height);
    }

    // ---- 其它 ----

    [Fact]
    public void FillBytesCommentsAndStrayBytesBetweenSegments_AreSkipped()
    {
        var data = JpegTestData.Asset("baseline-420.jpg");
        var complete = Decode(data);
        var sof = JpegTestData.FindHeaderMarker(data, 0xC0);

        byte[] noise = [0x12, 0x34, 0xFF, 0xFF, 0xFF, .. JpegTestData.Segment(0xFE, "comment"u8.ToArray()), 0xFF];
        var image = Decode(JpegTestData.Insert(data, sof, noise));

        RasterAssert.EqualsReference(image, ToRgba(complete), complete.Width, complete.Height);
    }

    [Fact]
    public void Decode_HonoursCancellation()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Should.Throw<OperationCanceledException>(() => JpegDecoder.Instance.Decode(JpegTestData.Asset("baseline-420.jpg"), Options, source.Token));
    }

    [Fact]
    public void Decode_IsSafeToCallConcurrently()
    {
        var data = JpegTestData.Asset("progressive-approx.jpg");
        var expected = ToRgba(Decode(data));

        Parallel.For(0, 32, _ =>
        {
            var image = Decode(data);
            RasterAssert.EqualsReference(image, expected, image.Width, image.Height);
        });
    }

    private static byte[] ToRgba(RasterImage image)
    {
        var pixels = image.GetPixelSpan();
        var bytes = new byte[pixels.Length * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            bytes[i * 4] = pixels[i].R;
            bytes[(i * 4) + 1] = pixels[i].G;
            bytes[(i * 4) + 2] = pixels[i].B;
            bytes[(i * 4) + 3] = pixels[i].A;
        }

        return bytes;
    }
}
