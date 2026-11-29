using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// VP8 解码器对恶意与损坏输入的回归测试：尺寸上限先于分配、每个由文件声明的长度都对照剩余数据校验、
/// 截断的数据被拒绝而不是解出补零的画面、取消与并发。
/// </summary>
/// <remarks>
/// 损坏的样本都是在合法样本上做定点修改得到的，修改的是帧标记（前 3 字节）、宽高字段或分区表，
/// 这样每个测试只打一个检查点。截断边界的期望值是用 libwebp 1.3.2 的 dwebp 对同样截断的文件实测得到的。
/// </remarks>
public class Vp8DecoderRegressionTests
{
    private const string Photo = "photo-q90-strong-filter";
    private const string EightPartitions = "tall-partitions8";

    [Fact]
    public void HugeDeclaredSize_InATinyPayload_IsRejectedBeforeAnyLargeAllocation()
    {
        // 帧标记：关键帧、版本 0、显示、第一分区 2 字节；起始码；宽高都是 14 位的最大值 16383
        byte[] payload = [.. Tag(firstPartitionSize: 2), 0x9D, 0x01, 0x2A, 0xFF, 0x3F, 0xFF, 0x3F, 0, 0, 0, 0];
        Vp8Decoder.ReadSize(payload).ShouldBe((16383, 16383));

        var before = GC.GetAllocatedBytesForCurrentThread();
        Should.Throw<ImageDecodeLimitExceededException>(() => Decode(payload));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.ShouldBeLessThan(64 * 1024, "Nothing sized by the declared frame may be allocated before the limit check.");
    }

    [Fact]
    public void DeclaredSize_IsCheckedAgainstTheConfiguredLimit()
    {
        var options = new ImageDecodeOptions { MaxPixels = 96 * 64 - 1 };

        Should.Throw<ImageDecodeLimitExceededException>(() => Vp8Decoder.Decode(Vp8TestFiles.ReadPayload(Photo), options, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(9)]
    public void HeaderShorterThanTenBytes_IsCorrupt(int length)
    {
        var payload = Vp8TestFiles.ReadPayload(Photo).AsSpan(0, length).ToArray();

        Should.Throw<InvalidImageContentException>(() => Vp8Decoder.ReadSize(payload));
        Should.Throw<InvalidImageContentException>(() => Decode(payload));
    }

    [Fact]
    public void FirstPartitionSizePastTheEnd_IsCorrupt()
    {
        var payload = Vp8TestFiles.ReadPayload(Photo);
        var tooLarge = WithFirstPartitionSize(payload, payload.Length - Vp8FrameTag.Size + 1);

        var ex = Should.Throw<InvalidImageContentException>(() => Decode(tooLarge));
        ex.Message.ShouldContain("first partition");
        Should.Throw<InvalidImageContentException>(() => Vp8Decoder.ReadSize(tooLarge));
    }

    [Fact]
    public void FirstPartitionEndingInsideTheFrameHeader_IsCorrupt()
    {
        var payload = WithFirstPartitionSize(Vp8TestFiles.ReadPayload(Photo), 2);

        Should.Throw<InvalidImageContentException>(() => Decode(payload)).Message.ShouldContain("frame header");
    }

    [Fact]
    public void FirstPartitionTooShortForTheMacroblockModes_IsCorrupt()
    {
        var payload = Vp8TestFiles.ReadPayload(Photo);
        var shortened = WithFirstPartitionSize(payload, FirstPartitionSize(payload) / 2);

        Should.Throw<InvalidImageContentException>(() => Decode(shortened)).Message.ShouldContain("ends inside macroblock");
    }

    [Fact]
    public void InterFrame_IsCorrupt()
    {
        var payload = Vp8TestFiles.ReadPayload(Photo);
        payload[0] |= 1;

        Should.Throw<InvalidImageContentException>(() => Decode(payload)).Message.ShouldContain("inter frame");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public void UndefinedVersion_IsCorrupt(int version)
    {
        var payload = Vp8TestFiles.ReadPayload(Photo);
        payload[0] = (byte)((payload[0] & ~0x0E) | (version << 1));

        Should.Throw<InvalidImageContentException>(() => Decode(payload)).Message.ShouldContain("version");
    }

    [Fact]
    public void FrameMarkedAsNotShown_IsCorrupt()
    {
        var payload = Vp8TestFiles.ReadPayload(Photo);
        payload[0] &= unchecked((byte)~0x10);

        Should.Throw<InvalidImageContentException>(() => Decode(payload));
    }

    [Fact]
    public void MissingStartCode_IsCorrupt()
    {
        var payload = Vp8TestFiles.ReadPayload(Photo);
        payload[4] = 0x02;

        Should.Throw<InvalidImageContentException>(() => Decode(payload)).Message.ShouldContain("start code");
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    public void ZeroDimension_IsCorrupt(int field)
    {
        var payload = Vp8TestFiles.ReadPayload(Photo);
        payload[field] = 0;
        payload[field + 1] &= 0xC0;

        Should.Throw<InvalidImageContentException>(() => Decode(payload));
    }

    [Fact]
    public void PartitionSizeTableRunningPastTheEnd_IsCorrupt()
    {
        // 8 个分区要 21 字节的分区表，这里只留 20 字节
        var payload = Vp8TestFiles.ReadPayload(EightPartitions);
        var tableStart = Vp8FrameTag.Size + FirstPartitionSize(payload);
        var truncated = payload.AsSpan(0, tableStart + 20).ToArray();

        Should.Throw<InvalidImageContentException>(() => Decode(truncated)).Message.ShouldContain("partition sizes");
    }

    [Fact]
    public void PartitionSizeLargerThanTheRemainingData_IsCorrupt()
    {
        var payload = Vp8TestFiles.ReadPayload(EightPartitions);
        var tableStart = Vp8FrameTag.Size + FirstPartitionSize(payload);
        payload[tableStart + 3] = 0xFF;
        payload[tableStart + 4] = 0xFF;
        payload[tableStart + 5] = 0xFF;

        Should.Throw<InvalidImageContentException>(() => Decode(payload)).Message.ShouldContain("partition 2");
    }

    [Fact]
    public void EmptyLastPartition_IsCorrupt()
    {
        var payload = Vp8TestFiles.ReadPayload(EightPartitions);
        var tableStart = Vp8FrameTag.Size + FirstPartitionSize(payload);
        var lastStart = tableStart + 21;
        for (var p = 0; p < 7; p++)
        {
            var entry = tableStart + (p * 3);
            lastStart += payload[entry] | (payload[entry + 1] << 8) | (payload[entry + 2] << 16);
        }

        var truncated = payload.AsSpan(0, lastStart).ToArray();

        Should.Throw<InvalidImageContentException>(() => Decode(truncated)).Message.ShouldContain("last VP8 partition is empty");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TokenDataEndingEarly_IsCorrupt(int keepDivisor)
    {
        // 保留第一分区与 DCT 分区的一部分：截断处之后的宏块读到的只能是补零，必须整帧拒绝
        var payload = Vp8TestFiles.ReadPayload(Photo);
        var tokensStart = Vp8FrameTag.Size + FirstPartitionSize(payload);
        var keep = tokensStart + ((payload.Length - tokensStart) / (keepDivisor * 2));
        var truncated = payload.AsSpan(0, keep).ToArray();

        Should.Throw<InvalidImageContentException>(() => Decode(truncated)).Message.ShouldContain("ends inside macroblock");
    }

    [Theory]
    [InlineData(Photo, 2)]
    [InlineData(EightPartitions, 2)]
    [InlineData("blocks-q40-skip", 1)]
    public void TruncationBoundary_IsTheSameAsLibwebp(string name, int lastAcceptedCut)
    {
        // libwebp 的编码器在分区末尾多写了几个字节；解码器只在真的需要某个字节时才算截断。
        // 截掉不需要的字节照样解出同一张图，再多截一个字节就拒绝，两边都是 dwebp 实测的边界
        var payload = Vp8TestFiles.ReadPayload(name);
        var reference = Vp8TestFiles.ReadOpaqueReference(name);
        var (width, height) = Vp8Decoder.ReadSize(payload);

        for (var cut = 0; cut <= lastAcceptedCut; cut++)
        {
            var image = Decode(payload.AsSpan(0, payload.Length - cut).ToArray());
            RasterAssert.EqualsReference(image, reference, width, height);
        }

        var tooShort = payload.AsSpan(0, payload.Length - lastAcceptedCut - 1).ToArray();
        Should.Throw<InvalidImageContentException>(() => Decode(tooShort));
    }

    [Fact]
    public void CancelledToken_StopsTheDecode()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => Vp8Decoder.Decode(Vp8TestFiles.ReadPayload(Photo), ImageDecodeOptions.Default, cancellation.Token));
    }

    [Fact]
    public void ConcurrentDecodes_DoNotShareState()
    {
        string[] names = [Photo, EightPartitions, "blocks-q40-skip", "rose-q85", "odd-17x13"];
        var payloads = names.Select(Vp8TestFiles.ReadPayload).ToArray();
        var references = names.Select(Vp8TestFiles.ReadOpaqueReference).ToArray();

        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            var k = i % names.Length;
            var (width, height) = Vp8Decoder.ReadSize(payloads[k]);
            RasterAssert.EqualsReference(Decode(payloads[k]), references[k], width, height);
        });
    }

    private static RasterImage Decode(byte[] payload) => Vp8Decoder.Decode(payload, ImageDecodeOptions.Default, CancellationToken.None);

    /// <summary>关键帧、版本 0、显示，第一分区大小为 <paramref name="firstPartitionSize"/> 的 3 字节帧标记。</summary>
    private static byte[] Tag(int firstPartitionSize)
    {
        var tag = (firstPartitionSize << 5) | 0x10;
        return [(byte)tag, (byte)(tag >> 8), (byte)(tag >> 16)];
    }

    private static int FirstPartitionSize(byte[] payload) => (payload[0] | (payload[1] << 8) | (payload[2] << 16)) >> 5;

    private static byte[] WithFirstPartitionSize(byte[] payload, int size)
    {
        var copy = (byte[])payload.Clone();
        var tag = (payload[0] & 0x1F) | (size << 5);
        copy[0] = (byte)tag;
        copy[1] = (byte)(tag >> 8);
        copy[2] = (byte)(tag >> 16);
        return copy;
    }
}
