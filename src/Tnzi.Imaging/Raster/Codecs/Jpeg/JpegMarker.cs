namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// JPEG 标记码（ITU-T T.81 表 B.1）：每个标记是 <c>0xFF</c> 后跟这里的一个字节。
/// </summary>
internal static class JpegMarker
{
    /// <summary>标记前缀字节（B.1.1.2）。</summary>
    public const byte Prefix = 0xFF;

    /// <summary>熵编码数据里 <c>0xFF</c> 之后的填充字节：<c>FF 00</c> 表示一个数据字节 0xFF（B.1.1.5）。</summary>
    public const byte Stuffing = 0x00;

    /// <summary>基线顺序 DCT，Huffman 编码。</summary>
    public const byte Sof0 = 0xC0;

    /// <summary>扩展顺序 DCT，Huffman 编码。</summary>
    public const byte Sof1 = 0xC1;

    /// <summary>渐进 DCT，Huffman 编码。</summary>
    public const byte Sof2 = 0xC2;

    /// <summary>无损（顺序），Huffman 编码。</summary>
    public const byte Sof3 = 0xC3;

    /// <summary>定义 Huffman 表。</summary>
    public const byte Dht = 0xC4;

    /// <summary>差分（分层）顺序 DCT，Huffman 编码；0xC6、0xC7 是它的渐进与无损变体。</summary>
    public const byte Sof5 = 0xC5;

    /// <summary>分层模式的最后一个 Huffman 帧类型。</summary>
    public const byte Sof7 = 0xC7;

    /// <summary>保留给 JPEG 扩展（不是帧头）。</summary>
    public const byte Jpg = 0xC8;

    /// <summary>扩展顺序 DCT，算术编码；到 0xCF 为止都是算术编码的帧类型（0xCC 除外）。</summary>
    public const byte Sof9 = 0xC9;

    /// <summary>定义算术编码条件（只出现在算术编码的文件里，按普通段跳过）。</summary>
    public const byte Dac = 0xCC;

    /// <summary>最后一个算术编码的帧类型（差分无损）。</summary>
    public const byte Sof15 = 0xCF;

    /// <summary>第一个重启标记 RST0；RST0-RST7 循环使用（B.2.1）。</summary>
    public const byte Rst0 = 0xD0;

    /// <summary>最后一个重启标记 RST7。</summary>
    public const byte Rst7 = 0xD7;

    /// <summary>图像开始。</summary>
    public const byte Soi = 0xD8;

    /// <summary>图像结束。</summary>
    public const byte Eoi = 0xD9;

    /// <summary>扫描开始。</summary>
    public const byte Sos = 0xDA;

    /// <summary>定义量化表。</summary>
    public const byte Dqt = 0xDB;

    /// <summary>定义行数（与帧头高度为 0 搭配使用）。</summary>
    public const byte Dnl = 0xDC;

    /// <summary>定义重启间隔。</summary>
    public const byte Dri = 0xDD;

    /// <summary>APP0（JFIF）。</summary>
    public const byte App0 = 0xE0;

    /// <summary>APP1（Exif、XMP）。</summary>
    public const byte App1 = 0xE1;

    /// <summary>APP14（Adobe 颜色变换标记）。</summary>
    public const byte App14 = 0xEE;

    /// <summary>APP15，应用段的最后一个。</summary>
    public const byte App15 = 0xEF;

    /// <summary>注释。</summary>
    public const byte Com = 0xFE;

    /// <summary>算术编码临时标记，没有长度字段（B.1.1.3）。</summary>
    public const byte Tem = 0x01;

    /// <summary>重启标记的个数（RST0-RST7）。</summary>
    public const int RestartMarkerCount = 8;

    /// <summary>是不是重启标记 RST0-RST7。</summary>
    public static bool IsRestart(byte marker) => marker is >= Rst0 and <= Rst7;

    /// <summary>
    /// 是不是没有长度字段、独立出现的标记（SOI、EOI、RSTn、TEM，B.1.1.3）。
    /// </summary>
    public static bool IsStandalone(byte marker) => marker is Soi or Eoi or Tem || IsRestart(marker);
}
