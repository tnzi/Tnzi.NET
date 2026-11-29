namespace Tnzi.Storage.Tests;

/// <summary>
/// 上传后自动生成缩略图，是 BigTIFF 一类解析器死循环（公开披露为 GHSA-wmxv-xphr-5c9g）最短的可达路径：
/// 任何能上传的人传一个 24 字节的文件，扩展名随便起，若解码器空转就能占住一个线程几十秒。
/// </summary>
/// <remarks>
/// 生成器经 <c>ImageDecodeGuard</c> 解码，TIFF 解码器按文件头拒绝 BigTIFF；这里守的是「缩略图这条路确实走到了那道判定」：
/// 没有缩略图、不抛、记一条带着那个拒绝的 Warning，而且在时限内返回。
/// </remarks>
public class BigTiffThumbnailTests
{
    /// <summary>拒绝是毫秒级的；出问题的解码器一次要空转几十秒。</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData(false, ".jpg")]
    [InlineData(true, ".jpg")]
    [InlineData(false, ".tif")]
    [InlineData(true, ".tiff")]
    public async Task ABigTiffUpload_GetsNoThumbnail_WithoutHoldingTheThread(bool bigEndian, string extension)
    {
        var logger = new Mock<ILogger<FileThumbnailGenerator>>();
        var (generator, path, _) = await StoreAsync(BigTiffBomb(bigEndian), extension, logger.Object);

        var thumbnail = await RunWithinBudget(() => generator.GenerateAsync(path, extension, size: 24));

        Assert.Null(thumbnail);
        logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.Is<Exception?>(ex => ex is UnknownImageFormatException && ex.Message.Contains("BigTIFF")),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// 正控制：同一条路径上，经典 TIFF（扫描仪的默认格式）照常出图。这证明上面的「没有缩略图」来自那道判定，
    /// 而不是这个扩展名本来就不出图。
    /// </summary>
    [Theory]
    [InlineData(".tif")]
    [InlineData(".jpg")]
    public async Task AClassicTiffUpload_StillGetsAThumbnail(string extension)
    {
        var (generator, path, _) = await StoreAsync(ClassicTiff(), extension);

        var thumbnail = await RunWithinBudget(() => generator.GenerateAsync(path, extension, size: 0));

        Assert.False(string.IsNullOrEmpty(thumbnail));
    }

    private static async Task<(FileThumbnailGenerator Generator, string Path, string Key)> StoreAsync(
        byte[] content, string extension, ILogger<FileThumbnailGenerator>? logger = null)
    {
        var storage = new InMemoryFileStorage();
        var options = new StaticOptionsMonitor<StorageOptions>(new StorageOptions());
        var generator = new FileThumbnailGenerator(storage, options, logger);

        var key = $"uploads/scan{extension}";
        var path = await storage.UploadAsync(key, new MemoryStream(content));
        return (generator, path, key);
    }

    private static async Task<string?> RunWithinBudget(Func<Task<string?>> call)
    {
        // 放到线程池上：出问题时卡住的是同步的解析循环，在测试线程上直接调用的话计时器没有机会开始
        var running = Task.Run(call);
        var finished = await Task.WhenAny(running, Task.Delay(Budget));

        Assert.True(ReferenceEquals(finished, running),
            $"Thumbnail generation did not return within {Budget.TotalSeconds:0}s; the decoder is stuck in the BigTIFF entry loop.");

        return await running;
    }

    /// <summary>
    /// 公开披露的样本：24 字节的 BigTIFF，首个 IFD 声明 50 亿个条目，其后没有任何条目字节。
    /// </summary>
    private static byte[] BigTiffBomb(bool bigEndian) => bigEndian
        ?
        [
            0x4D, 0x4D, 0x00, 0x2B,                             // "MM"，魔数 43
            0x00, 0x08, 0x00, 0x00,                             // 偏移量字节数 8，保留 0
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10,     // 首个 IFD 在偏移 16
            0x00, 0x00, 0x00, 0x01, 0x2A, 0x05, 0xF2, 0x00,     // 条目数 5,000,000,000
        ]
        :
        [
            0x49, 0x49, 0x2B, 0x00,
            0x08, 0x00, 0x00, 0x00,
            0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0xF2, 0x05, 0x2A, 0x01, 0x00, 0x00, 0x00,
        ];

    /// <summary>
    /// 逐字节拼的经典 TIFF（魔数 42，小端）：40×30、8 位 RGB、不压缩、单条带，整幅一种颜色。
    /// </summary>
    private static byte[] ClassicTiff()
    {
        const int width = 40, height = 30, ifdOffset = 8;
        const ushort typeShort = 3, typeLong = 4;

        // 条目按标签号升序；BitsPerSample 三个值放在 IFD 之后
        (ushort Tag, ushort Type, uint Count, uint Value)[] entries =
        [
            (256, typeShort, 1, width),                 // ImageWidth
            (257, typeShort, 1, height),                // ImageLength
            (258, typeShort, 3, 0),                     // BitsPerSample（偏移，下面回填）
            (259, typeShort, 1, 1),                     // Compression: none
            (262, typeShort, 1, 2),                     // PhotometricInterpretation: RGB
            (273, typeLong, 1, 0),                      // StripOffsets（下面回填）
            (277, typeShort, 1, 3),                     // SamplesPerPixel
            (278, typeShort, 1, height),                // RowsPerStrip
            (279, typeLong, 1, width * height * 3)      // StripByteCounts
        ];

        var bitsOffset = ifdOffset + 2 + (entries.Length * 12) + 4;
        var pixelOffset = bitsOffset + 6;
        entries[2].Value = (uint)bitsOffset;
        entries[5].Value = (uint)pixelOffset;

        var bytes = new byte[pixelOffset + (width * height * 3)];
        "II"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), ifdOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(ifdOffset), (ushort)entries.Length);

        for (var i = 0; i < entries.Length; i++)
        {
            var at = bytes.AsSpan(ifdOffset + 2 + (i * 12));
            var (tag, type, count, value) = entries[i];
            BinaryPrimitives.WriteUInt16LittleEndian(at, tag);
            BinaryPrimitives.WriteUInt16LittleEndian(at[2..], type);
            BinaryPrimitives.WriteUInt32LittleEndian(at[4..], count);
            if (type == typeShort && count == 1)
                BinaryPrimitives.WriteUInt16LittleEndian(at[8..], (ushort)value);
            else
                BinaryPrimitives.WriteUInt32LittleEndian(at[8..], value);
        }

        for (var i = 0; i < 3; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(bitsOffset + (i * 2)), 8);

        for (var p = pixelOffset; p < bytes.Length; p += 3)
        {
            bytes[p] = 30;
            bytes[p + 1] = 120;
            bytes[p + 2] = 200;
        }

        return bytes;
    }
}
