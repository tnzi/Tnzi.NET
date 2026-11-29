using Tnzi.Imaging.Raster.Codecs;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 共用的 Exif 方向读取：带或不带 <c>"Exif\0\0"</c> 前缀、两种字节序、以及对上传者给出的偏移与计数的边界检查。
/// </summary>
public class ExifOrientationReaderTests
{
    /// <summary>
    /// 一份只有 IFD0 的 TIFF 结构：<paramref name="entries"/> 个条目里第一个是 Orientation（类型 <paramref name="type"/>、值 <paramref name="value"/>），
    /// 其余是无关标签；IFD 声明的条目数是 <paramref name="declaredCount"/>（默认等于实际条目数）。
    /// </summary>
    private static byte[] Tiff(bool littleEndian, int value, int type = 3, int entries = 1, int? declaredCount = null, uint ifdOffset = 8)
    {
        var data = new List<byte>();
        data.AddRange(littleEndian ? "II"u8.ToArray() : "MM"u8.ToArray());
        data.AddRange(U16(42));
        data.AddRange(U32(ifdOffset));
        data.AddRange(U16(declaredCount ?? entries));
        for (var i = 0; i < entries; i++)
        {
            data.AddRange(U16(i == 0 ? 0x0112 : 0x010F));
            data.AddRange(U16(type));
            data.AddRange(U32(1));
            data.AddRange(U16(value));
            data.AddRange(U16(0));
        }

        data.AddRange(U32(0));
        return [.. data];

        byte[] U16(int v) => littleEndian ? [(byte)v, (byte)(v >> 8)] : [(byte)(v >> 8), (byte)v];

        byte[] U32(uint v) => littleEndian
            ? [(byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)]
            : [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
    }

    [Theory]
    [InlineData(true, 6)]
    [InlineData(false, 8)]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    public void Read_FindsTheOrientationInBothByteOrders(bool littleEndian, int orientation)
    {
        ExifOrientationReader.Read(Tiff(littleEndian, orientation)).ShouldBe(orientation);
    }

    [Fact]
    public void Read_AcceptsTheStructureWithOrWithoutTheExifPrefix()
    {
        var tiff = Tiff(littleEndian: false, 5);

        ExifOrientationReader.Read(tiff).ShouldBe(5);
        ExifOrientationReader.Read([.. "Exif\0\0"u8, .. tiff]).ShouldBe(5);
    }

    [Fact]
    public void Read_FindsTheTagAmongOtherEntries()
    {
        // 方向标签排在第一个，后面跟两个无关条目：扫描在找到它时就返回
        ExifOrientationReader.Read(Tiff(littleEndian: true, 7, entries: 3)).ShouldBe(7);
    }

    [Fact]
    public void Read_EntryCountPastTheEnd_ReadsOnlyTheEntriesThatAreThere()
    {
        ExifOrientationReader.Read(Tiff(littleEndian: true, 6, declaredCount: 0xFFFF)).ShouldBe(6);
    }

    [Theory]
    [InlineData(0x0000FFF0u)] // 落在数据外
    [InlineData(0xFFFFFFFFu)] // 接近 2^32：按 32 位有符号数比较会变成负数
    [InlineData(0x00000002u)] // 落在 TIFF 头里
    public void Read_IfdOffsetOutsideTheData_IsIgnored(uint offset)
    {
        ExifOrientationReader.Read(Tiff(littleEndian: false, 6, ifdOffset: offset)).ShouldBe(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(0xFFFF)]
    public void Read_ValueOutsideOneToEight_IsIgnored(int value)
    {
        ExifOrientationReader.Read(Tiff(littleEndian: true, value)).ShouldBe(1);
    }

    [Fact]
    public void Read_OrientationWithAWrongFieldType_IsIgnored()
    {
        ExifOrientationReader.Read(Tiff(littleEndian: true, 6, type: 4)).ShouldBe(1);
    }

    [Fact]
    public void Read_DataThatIsNotATiffStructure_IsIgnored()
    {
        ExifOrientationReader.Read([]).ShouldBe(1);
        ExifOrientationReader.Read("Exif\0\0"u8).ShouldBe(1);
        ExifOrientationReader.Read("II*\0"u8).ShouldBe(1);
        ExifOrientationReader.Read([(byte)'I', (byte)'M', 42, 0, 8, 0, 0, 0, 0, 0]).ShouldBe(1);
        ExifOrientationReader.Read([(byte)'I', (byte)'I', 43, 0, 8, 0, 0, 0, 0, 0]).ShouldBe(1);
    }

    [Fact]
    public void Read_IfdThatEndsInsideItsFirstEntry_IsIgnored()
    {
        var tiff = Tiff(littleEndian: true, 6);

        ExifOrientationReader.Read(tiff.AsSpan(0, 8 + 2 + 11)).ShouldBe(1);
    }
}
