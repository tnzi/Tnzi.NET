namespace Tnzi.Imaging.Tests;

/// <summary>
/// 手工拼装与改写 JPEG 字节的小工具：按标记找段、拼段、删段，供回归测试构造畸形输入。
/// </summary>
internal static class JpegTestData
{
    public const string AssetDirectory = "Raster/Jpeg/Assets/";

    /// <summary>读一个样本。</summary>
    public static byte[] Asset(string name) => RasterAssert.ReadAsset($"{AssetDirectory}{name}");

    /// <summary>一个标记段：<c>FF marker</c>、两字节长度、内容。</summary>
    public static byte[] Segment(byte marker, params byte[] payload) =>
        [0xFF, marker, (byte)((payload.Length + 2) >> 8), (byte)(payload.Length + 2), .. payload];

    /// <summary>
    /// 第 <paramref name="occurrence"/> 个（0 起）位于段边界上的 <paramref name="marker"/> 的位置，
    /// 只在第一个 SOS 之前按段长跳着找（不会误认熵编码数据里的字节）；找不到时返回 -1。
    /// </summary>
    public static int FindHeaderMarker(byte[] data, byte marker, int occurrence = 0)
    {
        var position = 2;
        while (position + 4 <= data.Length && data[position] == 0xFF)
        {
            var code = data[position + 1];
            if (code == marker && occurrence-- == 0)
            {
                return position;
            }

            if (code == 0xDA)
            {
                return -1;
            }

            position += 2 + ((data[position + 2] << 8) | data[position + 3]);
        }

        return -1;
    }

    /// <summary>从 <paramref name="start"/> 起第一个 <c>FF marker</c> 的位置（在熵编码数据里找 RSTn、SOS 用）。</summary>
    public static int FindBytes(byte[] data, byte marker, int start = 2)
    {
        for (var i = start; i + 1 < data.Length; i++)
        {
            if (data[i] == 0xFF && data[i + 1] == marker)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>删掉位于 <paramref name="position"/> 的整个标记段。</summary>
    public static byte[] RemoveSegment(byte[] data, int position)
    {
        var length = 2 + ((data[position + 2] << 8) | data[position + 3]);
        return [.. data.AsSpan(0, position), .. data.AsSpan(position + length)];
    }

    /// <summary>在 <paramref name="position"/> 处插入字节。</summary>
    public static byte[] Insert(byte[] data, int position, ReadOnlySpan<byte> bytes) =>
        [.. data.AsSpan(0, position), .. bytes, .. data.AsSpan(position)];

    /// <summary>复制一份并改一个字节。</summary>
    public static byte[] Patch(byte[] data, int position, byte value)
    {
        var copy = (byte[])data.Clone();
        copy[position] = value;
        return copy;
    }

    /// <summary>一张全 1 的 8 位量化表（DQT 段，表 0）。</summary>
    public static byte[] UnitQuantizationTable()
    {
        var payload = new byte[65];
        payload.AsSpan(1).Fill(1);
        return Segment(0xDB, payload);
    }

    /// <summary>
    /// 只含一个符号、码字为一位 <c>0</c> 的 Huffman 表（DHT 段）。
    /// </summary>
    /// <param name="tableClass">0 = DC，1 = AC。</param>
    /// <param name="symbol">那个符号。</param>
    public static byte[] SingleSymbolHuffmanTable(int tableClass, byte symbol)
    {
        var payload = new byte[1 + 16 + 1];
        payload[0] = (byte)(tableClass << 4);
        payload[1] = 1;
        payload[17] = symbol;
        return Segment(0xC4, payload);
    }

    /// <summary>单分量帧头（8 位精度）。</summary>
    public static byte[] GrayFrame(byte marker, int width, int height, byte sampling = 0x11) =>
        Segment(marker, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, sampling, 0);

    /// <summary>单分量扫描头。</summary>
    public static byte[] GrayScan(int spectralStart, int spectralEnd, int high, int low) =>
        Segment(0xDA, 1, 1, 0x00, (byte)spectralStart, (byte)spectralEnd, (byte)((high << 4) | low));
}
