namespace Tnzi.Imaging.Tests;

/// <summary>
/// 门面的第二道防线：解码器漏出来的运行时异常在公开入口上变成「内容损坏」（400），而不是 500。
/// </summary>
public class ImageCodecFacadeTests
{
    /// <summary>
    /// 4×4 灰度、Deflate 压缩的 TIFF，zlib 头带预置字典标志（FDICT）：.NET 的解压流对它抛 <c>ZLibException</c>，
    /// 一个 <see cref="IOException"/>，不在解码器契约里。
    /// </summary>
    private const string TiffWithPresetDictionary =
        "SUkqABIAAAB4IAAAAAFjAAAABwAAAQQAAQAAAAQAAAABAQQAAQAAAAQAAAACAQMAAQAAAAgAAAADAQMAAQAAAAgAAAAGAQMAAQAAAAEAAAARAQQAAQAAAAgAAAAXAQQAAQAAAAkAAAAAAAAA";

    [Fact]
    public void ADecompressorFault_IsReportedAsCorruptContent()
    {
        var bytes = Convert.FromBase64String(TiffWithPresetDictionary);

        var ex = Should.Throw<InvalidImageContentException>(() => ImageCodec.Decode(bytes));

        ex.HttpStatusCode.ShouldBe(400);
    }

    [Fact]
    public void EmptyOrUnrecognisedBytes_AreAnUnknownFormat()
    {
        Should.Throw<UnknownImageFormatException>(() => ImageCodec.Decode([]));
        Should.Throw<UnknownImageFormatException>(() => ImageCodec.Identify("not an image"u8));
        ImageCodec.DetectFormat("not an image"u8).ShouldBeNull();
    }
}
