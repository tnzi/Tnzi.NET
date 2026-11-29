namespace Tnzi.Imaging.Tests;

/// <summary>
/// 测试里手写传真 / LZW 码流用的位写入器（高位在前）。
/// </summary>
internal sealed class MsbBitWriter
{
    private readonly List<byte> _bytes = [];
    private int _bitCount;

    /// <summary>按 0/1 字符串写码字，例如 T.4 表里的 <c>"010011011"</c>。</summary>
    public MsbBitWriter Bits(string code)
    {
        foreach (var c in code)
        {
            Bit(c == '1');
        }

        return this;
    }

    /// <summary>写一个 <paramref name="width"/> 位宽的值。</summary>
    public MsbBitWriter Value(int value, int width)
    {
        for (var i = width - 1; i >= 0; i--)
        {
            Bit(((value >> i) & 1) == 1);
        }

        return this;
    }

    /// <summary>补 0 到字节边界，返回全部字节。</summary>
    public byte[] ToArray() => [.. _bytes];

    private void Bit(bool one)
    {
        if ((_bitCount & 7) == 0)
        {
            _bytes.Add(0);
        }

        if (one)
        {
            _bytes[^1] |= (byte)(0x80 >> (_bitCount & 7));
        }

        _bitCount++;
    }
}
