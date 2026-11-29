namespace Tnzi.Imaging.Raster.Codecs.Jpeg;

/// <summary>
/// 编码用的 Huffman 表：每个符号的码字与码长（ITU-T T.81 C.2 的 EHUFCO / EHUFSI）。
/// </summary>
internal sealed class JpegHuffmanEncodingTable
{
    private readonly ushort[] _codes = new ushort[JpegHuffmanTable.MaxSymbols];
    private readonly byte[] _lengths = new byte[JpegHuffmanTable.MaxSymbols];

    /// <summary>
    /// 由码长计数与符号生成规范码字。
    /// </summary>
    /// <param name="counts">16 个码长计数。</param>
    /// <param name="symbols">按码字顺序排列的符号。</param>
    public JpegHuffmanEncodingTable(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
    {
        Counts = counts.ToArray();
        Symbols = symbols.ToArray();

        var code = 0;
        var index = 0;
        for (var length = 1; length <= JpegHuffmanTable.MaxCodeLength; length++)
        {
            for (var i = 0; i < counts[length - 1]; i++)
            {
                var symbol = symbols[index++];
                _codes[symbol] = (ushort)code;
                _lengths[symbol] = (byte)length;
                code++;
            }

            code <<= 1;
        }
    }

    /// <summary>码长计数（写进 DHT 段）。</summary>
    public byte[] Counts { get; }

    /// <summary>符号（写进 DHT 段）。</summary>
    public byte[] Symbols { get; }

    /// <summary>写一个符号的码字。</summary>
    public void Write(JpegBitWriter writer, int symbol) => writer.WriteBits(_codes[symbol], _lengths[symbol]);
}
