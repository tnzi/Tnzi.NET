namespace Tnzi.Imaging.Tests;

/// <summary>
/// CCITT 压缩的 TIFF（传真与扫描件）经每一个解码入口都只以允许的方式结束：解出一张图，或者以格式异常拒绝。
/// </summary>
/// <remarks>
/// <para>
/// <b>要防的缺陷形状</b>（公开披露为 GHSA-v76p-62qx-wwq2 与 GHSA-jj3q-cwqj-842r）：分块 TIFF 的 CCITT 解压器按整幅图宽
/// 逐行写进按块宽分配的缓冲区；条带上的 Modified Huffman 与 T4 让一串补充码累加成一个超长游程一次写出；
/// 写入器都不查边界，越界长度由文件决定（堆越界写，确定性地放倒进程）。
/// </para>
/// <para>
/// 本包的解码器按条带或块自己的宽度写行，每个游程写之前都对行宽检查。这里在模块的公开入口上验证这一点：
/// 这些形态（含随便填的像素数据）可以被解开，也可以被判为损坏，但不允许出现任何别的结局。
/// 解码器层面逐码字的回归测试在 <c>Raster/Tiff/</c> 下。
/// </para>
/// </remarks>
public class CcittTiffSafetyTests
{
    private static readonly ImageEditor Editor = new();
    private static readonly QrCodeReader Reader = new();
    private static readonly TimeSpan HangBudget = TimeSpan.FromSeconds(30);

    /// <summary>本模块把外来字节交给解码器的每一个公开入口（<see cref="QrCodeReader"/> 单独测）。</summary>
    private static readonly Dictionary<string, Func<byte[], Task>> DecodeEntryPoints = new()
    {
        ["ImageDecodeGuard.Load(byte[])"] = bytes => Run(() => ImageDecodeGuard.Load(bytes)),
        ["ImageDecodeGuard.Load(Stream)"] = bytes => Run(() => ImageDecodeGuard.Load(new MemoryStream(bytes))),
        ["ImageDecodeGuard.Load(non-seekable Stream)"] = bytes => Run(() => ImageDecodeGuard.Load(new NonSeekableStream(bytes))),
        ["ImageDecodeGuard.LoadAsync(byte[])"] = bytes => ImageDecodeGuard.LoadAsync(bytes),
        ["ImageDecodeGuard.LoadAsync(non-seekable Stream)"] = bytes => ImageDecodeGuard.LoadAsync(new NonSeekableStream(bytes)),
        ["BitmapExtensions.LoadFromBytes"] = bytes => Run(() => BitmapExtensions.LoadFromBytes(bytes)),
        ["BitmapExtensions.LoadFromStreamAsync"] = bytes => BitmapExtensions.LoadFromStreamAsync(new MemoryStream(bytes)),
        // 扩展名只决定 CanEdit 与输出格式，解码时照样按内容判定格式
        ["ImageEditor.EditAsync(.jpg)"] = bytes => Editor.EditAsync(bytes, "photo.jpg", new ImageEditRequest()),
    };

    public static TheoryData<string, ushort, bool, bool> AdvisoryShapes()
    {
        var data = new TheoryData<string, ushort, bool, bool>();
        foreach (var entry in DecodeEntryPoints.Keys)
        {
            foreach (var bigEndian in new[] { false, true })
            {
                // 分块 + 三种 CCITT 压缩
                data.Add(entry, TiffSamples.CompressionModifiedHuffman, true, bigEndian);
                data.Add(entry, TiffSamples.CompressionCcittT4, true, bigEndian);
                data.Add(entry, TiffSamples.CompressionCcittT6, true, bigEndian);

                // 条带上的 Modified Huffman 与 T4
                data.Add(entry, TiffSamples.CompressionModifiedHuffman, false, bigEndian);
                data.Add(entry, TiffSamples.CompressionCcittT4, false, bigEndian);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AdvisoryShapes))]
    public async Task ACcittTiffWithArbitraryData_DecodesOrIsRejectedAsCorrupt(string entry, ushort compression, bool tiled, bool bigEndian)
    {
        var tiff = TiffSamples.Pages(bigEndian, TiffSamples.Ccitt(compression, tiled));

        await EndsInAnAllowedWay(() => DecodeEntryPoints[entry](tiff), entry);
    }

    [Fact]
    public async Task TheCompressionTag_IsReadWhetherItIsAShortOrALong()
    {
        // 规范写 SHORT，读取方都要认两种：按 LONG 写的 Group 4 照样是一张能解的全白页
        var tiff = TiffSamples.Pages(bigEndian: false, TiffSamples.WhiteGroup4Strip(width: 16, height: 3) with { CompressionAsLong = true });

        var image = await ImageDecodeGuard.LoadAsync(tiff);

        image.Width.ShouldBe(16);
        image[15, 2].R.ShouldBe((byte)255);
    }

    [Fact]
    public void OnlyTheFirstPageIsRead_SoAnArbitraryPageAfterItCannotMatter()
    {
        var tiff = TiffSamples.Pages(bigEndian: false, TiffSamples.Uncompressed(4, 4), TiffSamples.Ccitt(TiffSamples.CompressionCcittT4, tiled: false));

        var image = ImageDecodeGuard.Load(tiff);

        image.Width.ShouldBe(4);
        image.Height.ShouldBe(4);
    }

    [Fact]
    public async Task ATiffThatDoesNotStartTheStream_IsReadFromTheCurrentPosition()
    {
        var bytes = TiffSamples.Pages(bigEndian: false, TiffSamples.WhiteGroup4Strip(width: 16, height: 3));
        var prefixed = new byte[3 + bytes.Length];
        bytes.CopyTo(prefixed, 3);
        using var stream = new MemoryStream(prefixed) { Position = 3 };

        var image = await ImageDecodeGuard.LoadAsync(stream);

        image.Width.ShouldBe(16);
    }

    #region 正控制

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStripGroup4Tiff_Decodes(bool bigEndian)
    {
        // 扫描件与传真件最常见的形态
        var tiff = TiffSamples.Pages(bigEndian, TiffSamples.WhiteGroup4Strip(width: 16, height: 3));

        foreach (var (entry, decode) in DecodeEntryPoints)
        {
            await Should.NotThrowAsync(() => decode(tiff), entry);
        }

        var image = ImageDecodeGuard.Load(tiff);
        image.Width.ShouldBe(16);
        image.Height.ShouldBe(3);
        image[15, 2].R.ShouldBe((byte)255);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATiledTiffWithoutCcitt_Decodes(bool bigEndian)
    {
        var tiff = TiffSamples.Pages(bigEndian, TiffSamples.Uncompressed(16, 16, tiled: true));

        var image = await ImageDecodeGuard.LoadAsync(tiff);

        image.Width.ShouldBe(16);
        image.Height.ShouldBe(16);
    }

    [Fact]
    public async Task QrCodeReader_TurnsACorruptCcittTiffIntoNotAReadableImage_OrReadsIt()
    {
        var tiff = TiffSamples.Pages(bigEndian: false, TiffSamples.Ccitt(TiffSamples.CompressionCcittT6, tiled: true));

        try
        {
            var result = await Reader.ReadAsync(tiff);
            result.Found.ShouldBeFalse();
        }
        catch (ArgumentException ex)
        {
            ex.InnerException.ShouldBeAssignableTo<ImageFormatException>();
        }
    }

    [Fact]
    public async Task QrCodeReader_ReadsAStripGroup4Tiff()
    {
        var tiff = TiffSamples.Pages(bigEndian: false, TiffSamples.WhiteGroup4Strip(width: 32, height: 32));

        var result = await Reader.ReadAsync(tiff);

        // 一张空白页里没有码：返回「没找到」而不是抛
        result.Found.ShouldBeFalse();
    }

    #endregion

    private static Task Run(Func<RasterImage> decode)
    {
        decode();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 在线程池上跑、带时限：解出来或抛格式异常都算通过，其余异常、超时都算失败。
    /// </summary>
    private static async Task EndsInAnAllowedWay(Func<Task> call, string what)
    {
        // 时限只用来抓「不返回」：这些样本正常几毫秒就结束，30 秒给满负荷的 CI 留足余量，又远小于挂死。
        var running = Task.Run(call);
        var finished = await Task.WhenAny(running, Task.Delay(HangBudget));
        finished.ShouldBeSameAs(running, $"{what} did not return within {HangBudget.TotalSeconds:0}s.");

        try
        {
            await running;
        }
        catch (ImageFormatException)
        {
        }
    }
}
