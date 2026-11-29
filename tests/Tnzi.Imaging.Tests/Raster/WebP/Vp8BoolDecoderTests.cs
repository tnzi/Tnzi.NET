using Tnzi.Imaging.Raster.Codecs.WebP;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// VP8 布尔熵解码器：与规范的参考编码器往返一致，只读自己的分区，读过末尾时补零并标记、而且一定前进。
/// </summary>
public class Vp8BoolDecoderTests
{
    [Fact]
    public void RoundTrip_WithRandomProbabilities_ReproducesEveryBit()
    {
        var random = new Random(6386);
        var encoder = new Vp8TestBoolEncoder();
        var probabilities = new int[20_000];
        var bits = new bool[probabilities.Length];
        for (var i = 0; i < bits.Length; i++)
        {
            probabilities[i] = random.Next(256);
            bits[i] = random.Next(256) >= probabilities[i];
            encoder.WriteBit(probabilities[i], bits[i]);
        }

        var data = encoder.Finish();
        var decoder = new Vp8BoolDecoder(data, 0, data.Length);
        for (var i = 0; i < bits.Length; i++)
        {
            decoder.ReadBit(probabilities[i]).ShouldBe(bits[i], $"bit {i}");
        }

        decoder.IsPastEnd.ShouldBeFalse();
    }

    [Fact]
    public void Literals_AndSignedFields_RoundTrip()
    {
        var encoder = new Vp8TestBoolEncoder();
        encoder.WriteLiteral(0x5A, 7);
        encoder.WriteLiteral(9, 4);
        encoder.WriteLiteral(1, 1);
        encoder.WriteLiteral(0, 1);
        encoder.WriteLiteral(1, 1);
        encoder.WriteLiteral(33, 6);
        encoder.WriteLiteral(0, 1);
        var data = encoder.Finish();

        var decoder = new Vp8BoolDecoder(data, 0, data.Length);
        decoder.ReadLiteral(7).ShouldBe(0x5A);
        decoder.ReadSignedLiteral(4).ShouldBe(-9);
        decoder.ReadOptionalSigned(6).ShouldBe(0);
        decoder.ReadOptionalSigned(6).ShouldBe(33);
    }

    [Fact]
    public void ReadsOnlyItsOwnPartition()
    {
        // 同一个缓冲区里两段各自编码的数据：第二段的解码器从它的起点开始，不受第一段影响
        var first = new Vp8TestBoolEncoder();
        first.WriteLiteral(0x1234, 16);
        var second = new Vp8TestBoolEncoder();
        second.WriteLiteral(0xBEEF, 16);
        byte[] a = first.Finish();
        byte[] b = second.Finish();
        byte[] data = [.. a, .. b];

        new Vp8BoolDecoder(data, 0, a.Length).ReadLiteral(16).ShouldBe(0x1234);
        new Vp8BoolDecoder(data, a.Length, b.Length).ReadLiteral(16).ShouldBe(0xBEEF);
    }

    [Fact]
    public void EmptyPartition_IsPastTheEndFromTheStart()
    {
        var decoder = new Vp8BoolDecoder([1, 2, 3], 3, 0);

        decoder.IsPastEnd.ShouldBeTrue();
        decoder.ReadLiteral(8).ShouldBe(0);
    }

    [Fact]
    public void ReadingPastTheEnd_YieldsZeros_AndAlwaysMakesProgress()
    {
        var decoder = new Vp8BoolDecoder([0x00, 0x00], 0, 2);

        // 远多于数据所能提供的位：每一次都确定地返回，不越界、不停在原地
        for (var i = 0; i < 100_000; i++)
        {
            decoder.ReadBit(i % 256).ShouldBeFalse();
        }

        decoder.IsPastEnd.ShouldBeTrue();
    }

    [Fact]
    public void PastTheEnd_IsFlaggedOnlyWhenAByteBeyondThePartitionIsNeeded()
    {
        // 一个字节的分区（后面那个 0xFF 属于别的分区）：第 1 位把 range 从 255 收到 128，不必移位；
        // 第 2 位把 range 收到 64、移出 1 位，窗口里已经没有备用的位；第 3 位才真的需要下一个字节
        var decoder = new Vp8BoolDecoder([0x00, 0xFF], 0, 1);
        decoder.IsPastEnd.ShouldBeFalse();

        decoder.ReadBit(128).ShouldBeFalse();
        decoder.ReadBit(128).ShouldBeFalse();
        decoder.IsPastEnd.ShouldBeFalse();
        decoder.ReadBit(128).ShouldBeFalse();
        decoder.IsPastEnd.ShouldBeTrue();
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, -1)]
    [InlineData(2, 2)]
    public void PartitionOutsideTheData_IsAProgrammingError(int offset, int length)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new Vp8BoolDecoder(new byte[3], offset, length));
    }
}
