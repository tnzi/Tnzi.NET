using System.Buffers.Binary;
using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

using static Tnzi.Imaging.Tests.Vp8LStreamBuilder;

/// <summary>
/// 针对具体攻击形状的回归测试：小文件声明巨大尺寸、长度越界、非法前缀码、回溯越界、缓存与调色板下标越界、alpha 平面不足。
/// </summary>
public class WebPRegressionTests
{
    private static readonly ImageDecodeOptions Options = ImageDecodeOptions.Default;

    [Fact]
    public void HugeVp8XCanvas_InATinyFile_IsRejectedBeforeAllocating()
    {
        // 16384x16384 的画布 = 2.68 亿像素，后面只跟一个 1x1 的码流
        var data = Riff(Vp8X(16384, 16384, 0x10), Chunk("VP8L", TinyLosslessPayload()));
        data.Length.ShouldBeLessThan(100);

        WebPDecoder.Instance.Identify(data, Options).Width.ShouldBe(16384);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None));
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1 << 20);
    }

    [Fact]
    public void HugeAnimatedCanvas_IsRejectedBeforeAllocating()
    {
        var frame = new byte[16];
        var data = Riff(Vp8X(1 << 24, 1 << 24, 0x02), Chunk("ANMF", [.. frame, .. Chunk("VP8L", TinyLosslessPayload())]));

        Should.Throw<ImageDecodeLimitExceededException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None));
    }

    [Fact]
    public void HugeLosslessHeader_IsRejectedBeforeAllocating()
    {
        var data = LosslessFile(16384, 16384, w => WriteConstantImage(w, 0xFF000000, true));

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None));
        (GC.GetAllocatedBytesForCurrentThread() - before).ShouldBeLessThan(1 << 20);
    }

    [Fact]
    public void ChunkLengthPastTheEnd_IsCorrupt()
    {
        var data = Riff(Chunk("VP8L", TinyLosslessPayload()));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), 0xFFFFFFF0);

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None));
        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Identify(data, Options));
    }

    [Fact]
    public void ChunkLengthPastTheRiffSize_IsCorrupt_EvenIfTheFileHasMoreBytes()
    {
        var data = Riff(Chunk("VP8L", TinyLosslessPayload()));
        var padded = data.Concat(new byte[64]).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(padded.AsSpan(16), (uint)(data.Length - 20 + 10));

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(padded, Options, CancellationToken.None));
    }

    [Fact]
    public void TrailingBytesAfterTheRiffPayload_AreIgnored()
    {
        var data = Riff(Chunk("VP8L", TinyLosslessPayload()));
        var padded = data.Concat(new byte[] { 1, 2, 3, 4, 5 }).ToArray();

        WebPDecoder.Instance.Decode(padded, Options, CancellationToken.None).Width.ShouldBe(1);
    }

    [Fact]
    public void RiffSizeLargerThanTheFile_IsAcceptedWhenTheImageIsComplete()
    {
        var data = Riff(Chunk("VP8L", TinyLosslessPayload()));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 100_000);

        WebPDecoder.Instance.Decode(data, Options, CancellationToken.None).Width.ShouldBe(1);
    }

    [Theory]
    [InlineData(new byte[] { 1, 1, 1 }, "over-subscribed")]
    [InlineData(new byte[] { 1, 2, 2, 2 }, "over-subscribed")]
    [InlineData(new byte[] { 1, 2 }, "incomplete")]
    [InlineData(new byte[] { 2, 2, 2, 0 }, "incomplete")]
    [InlineData(new byte[] { 0, 0, 0 }, "no symbols")]
    [InlineData(new byte[] { 16, 1 }, "code length")]
    public void InvalidPrefixCodeLengths_AreRejected(byte[] lengths, string reason)
    {
        Should.Throw<InvalidImageContentException>(() => Vp8LPrefixCode.Build(lengths)).Message.ShouldContain(reason);
    }

    [Fact]
    public void SingleSymbolCode_IsLegal_AndConsumesNoBits()
    {
        var code = Vp8LPrefixCode.Build([0, 0, 7, 0]);
        var reader = new Vp8LBitReader([]);

        code.ReadSymbol(ref reader).ShouldBe(2);
    }

    [Fact]
    public void OverSubscribedCodeLengthCode_InTheBitstream_IsCorrupt()
    {
        // 普通码长码：4 个码长码的码长（符号 17、18、0、1）都写 1 = 三个以上长度为 1 的码
        var data = LosslessFile(2, 2, w =>
        {
            w.WriteBits(0, 1); // 无变换
            w.WriteBits(0, 1); // 无颜色缓存
            w.WriteBits(0, 1); // 无元前缀码
            w.WriteBits(0, 1); // 普通码长码
            w.WriteBits(0, 4); // 4 个码长码码长
            for (var i = 0; i < 4; i++)
            {
                w.WriteBits(1, 3);
            }
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("over-subscribed");
    }

    [Fact]
    public void IncompleteCodeLengthCode_InTheBitstream_IsCorrupt()
    {
        var data = LosslessFile(2, 2, w =>
        {
            w.WriteBits(0, 3);
            w.WriteBits(0, 1);
            w.WriteBits(0, 4);
            w.WriteBits(1, 3);
            w.WriteBits(2, 3);
            w.WriteBits(0, 3);
            w.WriteBits(0, 3);
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("incomplete");
    }

    [Fact]
    public void BackwardReferenceBeforeTheFirstPixel_IsCorrupt()
    {
        // 第一个符号就是复制（长度前缀 0 = 1 个像素），距离码 1 = 正上方一行：此时一个像素都还没有
        var data = LosslessFile(4, 1, w =>
        {
            w.WriteBits(0, 3);
            var green = WriteCode(w, GreenAlphabet, 256);
            WriteSingleSymbolCode(w, 0);
            WriteSingleSymbolCode(w, 0);
            WriteSingleSymbolCode(w, 0);
            WriteSingleSymbolCode(w, 0);
            green.WriteSymbol(w, 256);
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("before the first pixel");
    }

    [Fact]
    public void BackwardReferenceLongerThanTheImage_IsCorrupt()
    {
        // 一个字面量，再复制 25 个像素（距离 1），而图像只剩 3 个像素：libwebp 拒绝，这里也拒绝
        var data = LosslessFile(4, 1, w =>
        {
            w.WriteBits(0, 3);
            WriteLiteralThenCopy(w, 256 + 9);
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("past the end of the image");
    }

    [Fact]
    public void BackwardReferenceLongerThanTheImage_ReviewerSample_IsCorrupt()
    {
        // 2x2：一个字面量，再以距离 1 复制至少 1024 个像素（libwebp 报错）
        var data = Convert.FromBase64String("UklGRjwAAABXRUJQVlA4TDAAAAAvAUAAEABAAhAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAwK9D/9H8=");

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("past the end of the image");
    }

    [Fact]
    public void BackwardReferenceEndingExactlyAtTheImageEnd_IsAccepted()
    {
        // 长度前缀 2 = 复制 3 个像素，正好填满 4x1 图像剩下的 3 个像素
        var data = LosslessFile(4, 1, w =>
        {
            w.WriteBits(0, 3);
            WriteLiteralThenCopy(w, 256 + 2);
        });

        var image = WebPDecoder.Instance.Decode(data, Options, CancellationToken.None);
        for (var x = 0; x < 4; x++)
        {
            image[x, 0].ShouldBe(new Rgba32(20, 7, 30, 255));
        }
    }

    [Fact]
    public void AlphaBackwardReferenceLongerThanThePlane_IsCorrupt()
    {
        // ALPH 的无损流没有头，尺寸来自帧（这里 4x1），越界规则相同
        var stream = Headerless(w =>
        {
            w.WriteBits(0, 3);
            WriteLiteralThenCopy(w, 256 + 9);
        });

        Should.Throw<InvalidImageContentException>(() => WebPAlphaDecoder.Decode([1, .. stream], 4, 1, CancellationToken.None)).Message.ShouldContain("past the end of the image");
    }

    [Fact]
    public void ColorCacheSymbolsWithoutACache_CannotBeDeclared()
    {
        // 没有颜色缓存时绿色字母表只有 280 个符号：max_symbol 声明 281 个码长即损坏
        var data = LosslessFile(2, 2, w =>
        {
            w.WriteBits(0, 3);
            w.WriteBits(0, 1);
            w.WriteBits(0, 4);
            w.WriteBits(1, 3);
            w.WriteBits(1, 3);
            w.WriteBits(0, 3);
            w.WriteBits(0, 3);
            w.WriteBits(1, 1);
            w.WriteBits(4, 3);
            w.WriteBits(281 - 2, 10);
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("alphabet of 280");
    }

    [Fact]
    public void CodeLengthRepeatPastTheAlphabet_IsCorrupt()
    {
        // 码长码只有符号 18（138 个零）；三次就越过 280 个符号的绿色字母表
        var data = LosslessFile(2, 2, w =>
        {
            w.WriteBits(0, 3);
            w.WriteBits(0, 1);
            w.WriteBits(0, 4);
            w.WriteBits(0, 3);
            w.WriteBits(1, 3);
            w.WriteBits(0, 3);
            w.WriteBits(0, 3);
            w.WriteBits(0, 1);
            for (var i = 0; i < 3; i++)
            {
                w.WriteBits(127, 7);
            }
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("past the end of its alphabet");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(15)]
    public void ColorCacheSizeOutOfRange_IsCorrupt(int bits)
    {
        var data = LosslessFile(2, 2, w =>
        {
            w.WriteBits(0, 1);
            w.WriteBits(1, 1);
            w.WriteBits((uint)bits, 4);
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("color cache");
    }

    [Fact]
    public void ColorIndexBeyondTheTable_IsTransparentBlack()
    {
        // 3 色调色板（每像素 2 位，一字节打包 4 个下标），下标 3 不在表内
        var data = LosslessFile(4, 1, w =>
        {
            w.WriteBits(1, 1);
            w.WriteBits(3, 2);
            w.WriteBits(3 - 1, 8);
            WriteConstantImage(w, 0xFF102030, false);
            w.WriteBits(0, 1);
            WriteConstantImage(w, 0xFF00E400, true);
        });

        var image = WebPDecoder.Instance.Decode(data, Options, CancellationToken.None);
        image[0, 0].ShouldBe(new Rgba32(0x10, 0x20, 0x30, 0xFF));
        image[1, 0].ShouldBe(new Rgba32(0x20, 0x40, 0x60, 0xFE));
        image[2, 0].ShouldBe(new Rgba32(0x30, 0x60, 0x90, 0xFD));
        image[3, 0].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void ColorIndexingTable_HoldsAtMost256Colors_AndLargerIndicesAreTransparent()
    {
        // 表大小字段只有 8 位（1..256）：最大的表照常解，没有打包时下标 0..255 全部落在 256 项之内
        var full = LosslessFile(2, 1, w =>
        {
            w.WriteBits(1, 1);
            w.WriteBits(3, 2);
            w.WriteBits(255, 8);
            WriteConstantImage(w, 0x01010101, false);
            w.WriteBits(0, 1);
            WriteConstantImage(w, 0xFF00FF00, true);
        });
        WebPDecoder.Instance.Decode(full, Options, CancellationToken.None)[1, 0].ShouldBe(new Rgba32(0, 0, 0, 0));

        var small = LosslessFile(2, 1, w =>
        {
            w.WriteBits(1, 1);
            w.WriteBits(3, 2);
            w.WriteBits(16, 8);
            WriteConstantImage(w, 0x01010101, false);
            w.WriteBits(0, 1);
            WriteConstantImage(w, 0xFF00C800, true);
        });
        WebPDecoder.Instance.Decode(small, Options, CancellationToken.None)[0, 0].ShouldBe(Rgba32.Transparent);
    }

    [Fact]
    public void TransformUsedTwice_IsCorrupt()
    {
        var data = LosslessFile(2, 2, w =>
        {
            w.WriteBits(1, 1);
            w.WriteBits(2, 2);
            w.WriteBits(1, 1);
            w.WriteBits(2, 2);
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("twice");
    }

    [Fact]
    public void EntropyImageReferencing65536Groups_FailsFastOnTheMissingCodes()
    {
        // 熵图像的每个像素都指向第 65535 组：要读 65536 组码，而码流在第一组之后就结束了
        var data = LosslessFile(64, 64, w =>
        {
            w.WriteBits(0, 1);
            w.WriteBits(0, 1);
            w.WriteBits(1, 1);
            w.WriteBits(0, 3);
            WriteConstantImage(w, 0xFFFFFF00, false);
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("ends before");
    }

    [Fact]
    public void ManyGroupsWithLargeTables_ExceedTheTableBudget()
    {
        // 512x512 的图，熵图像 128x128 引用 16384 个不同的码组，每组绿色码的码长是 1..15,15（一级表 256 项 + 二级表 128 项）。
        // 全部建出来要 600 多万项，超过「4M + 像素数」的预算：码表内存不能比图像本身大出一个量级
        var lengths = new long[GreenAlphabet];
        for (var i = 0; i < 15; i++)
        {
            lengths[i] = 1L << (14 - i);
        }

        lengths[15] = 1;
        var greenCode = Vp8LHuffmanCode.FromHistogram(lengths, 15);
        const int groups = 128 * 128;

        var data = LosslessFile(512, 512, w =>
        {
            w.WriteBits(0, 1);
            w.WriteBits(0, 1);
            w.WriteBits(1, 1);
            w.WriteBits(0, 3);

            w.WriteBits(0, 1);
            var entropyGreen = WriteCode(w, GreenAlphabet, [.. Enumerable.Range(0, 256)]);
            var entropyRed = WriteCode(w, 256, [.. Enumerable.Range(0, groups / 256)]);
            WriteSingleSymbolCode(w, 0);
            WriteSingleSymbolCode(w, 0);
            WriteSingleSymbolCode(w, 0);
            for (var i = 0; i < groups; i++)
            {
                entropyGreen.WriteSymbol(w, i & 0xFF);
                entropyRed.WriteSymbol(w, i >> 8);
            }

            for (var g = 0; g < groups; g++)
            {
                Vp8LPrefixCodeWriter.Write(w, greenCode);
                WriteSingleSymbolCode(w, 0);
                WriteSingleSymbolCode(w, 0);
                WriteSingleSymbolCode(w, 0);
                WriteSingleSymbolCode(w, 0);
            }
        });

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("table memory");
    }

    [Fact]
    public void TruncatedBitstream_IsCorrupt_NotZeroFilled()
    {
        var data = WebPAssets.Read("rose-im.webp");
        var truncated = data.AsSpan(0, data.Length / 2).ToArray();

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(truncated, Options, CancellationToken.None));
    }

    [Fact]
    public void UnknownBitstreamVersion_IsAnUnsupportedVariant()
    {
        var payload = TinyLosslessPayload();
        payload[4] |= 0x20;

        Should.Throw<UnknownImageFormatException>(() => WebPDecoder.Instance.Decode(Riff(Chunk("VP8L", payload)), Options, CancellationToken.None));
    }

    [Fact]
    public void CanvasAndBitstreamSizeMismatch_IsCorrupt()
    {
        var data = Riff(Vp8X(2, 1, 0), Chunk("VP8L", TinyLosslessPayload()));

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("canvas");
    }

    [Fact]
    public void AnimationFrameOutsideTheCanvas_IsCorrupt()
    {
        var header = new byte[16];
        WriteUInt24(header, 2);
        var data = Riff(Vp8X(4, 4, 0x02), Chunk("ANMF", [.. header, .. Chunk("VP8L", TinyLosslessPayload())]));

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None)).Message.ShouldContain("outside the canvas");
    }

    [Fact]
    public void AnimationFrameSizeMismatch_IsCorrupt()
    {
        var header = new byte[16];
        WriteUInt24(header.AsSpan(6), 1);
        var data = Riff(Vp8X(4, 4, 0x02), Chunk("ANMF", [.. header, .. Chunk("VP8L", TinyLosslessPayload())]));

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None));
    }

    [Fact]
    public void ExtendedFileWithoutBitstream_IsCorrupt()
    {
        var data = Riff(Vp8X(1, 1, 0), Chunk("EXIF", [1, 2, 3]));

        Should.Throw<InvalidImageContentException>(() => WebPDecoder.Instance.Decode(data, Options, CancellationToken.None));
    }

    [Fact]
    public void NotAWebPFile_IsUnknownFormat()
    {
        Should.Throw<UnknownImageFormatException>(() => WebPDecoder.Instance.Decode("RIFF\0\0\0\0WAVEfmt "u8.ToArray(), Options, CancellationToken.None));
        WebPDecoder.Instance.IsMatch("RIFF\0\0\0\0WAVE"u8).ShouldBeFalse();
        WebPDecoder.Instance.IsMatch("RIFF\0\0\0\0WEBP"u8).ShouldBeTrue();
    }

    [Fact]
    public void RawAlphaPlaneTooShort_IsCorrupt()
    {
        byte[] chunk = [0, .. new byte[(4 * 3) - 1]];

        Should.Throw<InvalidImageContentException>(() => WebPAlphaDecoder.Decode(chunk, 4, 3, CancellationToken.None)).Message.ShouldContain("needs 12");
    }

    [Fact]
    public void CompressedAlphaPlaneTruncated_IsCorrupt()
    {
        var data = WebPAssets.Read("lossy-alpha.webp");
        var alpha = WebPContainer.Parse(data).Frame.Alpha!.Value.Slice(data).ToArray();

        Should.Throw<InvalidImageContentException>(() => WebPAlphaDecoder.Decode(alpha.AsSpan(0, alpha.Length / 2), 96, 64, CancellationToken.None));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void UnknownAlphaCompression_IsCorrupt(int method)
    {
        Should.Throw<InvalidImageContentException>(() => WebPAlphaDecoder.Decode([(byte)method, 0, 0, 0, 0], 2, 2, CancellationToken.None));
    }

    [Fact]
    public void CompressedAlphaPlane_UsesTheGreenChannel()
    {
        var stream = Headerless(w =>
        {
            w.WriteBits(0, 1);
            WriteConstantImage(w, 0x11223344, true);
        });

        WebPAlphaDecoder.Decode([1, .. stream], 3, 2, CancellationToken.None).ShouldAllBe(a => a == 0x33);
    }

    [Fact]
    public void Decode_HonoursCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() => WebPDecoder.Instance.Decode(WebPAssets.Read("rose-im.webp"), Options, cancelled.Token));
    }

    /// <summary>
    /// 写一组码（绿色码含字面量 7 与长度前缀 <paramref name="lengthSymbol"/>，距离码单符号 1 = 距离 1），
    /// 再写一个字面量像素与一次复制（额外位全为 0）。调用方先写好变换、颜色缓存与元前缀码三个标志位。
    /// </summary>
    private static void WriteLiteralThenCopy(Vp8LBitWriter w, int lengthSymbol)
    {
        var green = WriteCode(w, GreenAlphabet, 7, lengthSymbol);
        WriteSingleSymbolCode(w, 20);
        WriteSingleSymbolCode(w, 30);
        WriteSingleSymbolCode(w, 255);
        WriteSingleSymbolCode(w, 1);
        green.WriteSymbol(w, 7);
        green.WriteSymbol(w, lengthSymbol);
        var prefix = lengthSymbol - 256;
        if (prefix >= 4)
        {
            w.WriteBits(0, (prefix - 2) >> 1);
        }
    }

    /// <summary>1x1 的最小 VP8L 块内容：一个由单符号码给出的不透明灰色像素。</summary>
    private static byte[] TinyLosslessPayload()
    {
        var file = LosslessFile(1, 1, w =>
        {
            w.WriteBits(0, 1);
            WriteConstantImage(w, 0xFF808080, true);
        });
        return file.AsSpan(20).ToArray();
    }
}
