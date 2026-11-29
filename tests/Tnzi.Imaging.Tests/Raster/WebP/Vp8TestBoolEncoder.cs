namespace Tnzi.Imaging.Tests;

/// <summary>
/// 测试用的 VP8 布尔熵编码器，照 RFC 6386 第 7.3 节的参考编码器写成，用来给解码器造已知内容的数据。
/// </summary>
internal sealed class Vp8TestBoolEncoder
{
    private readonly List<byte> _output = [];
    private uint _range = 255;
    private uint _bottom;
    private int _bitCount = 24;

    /// <summary>按概率 <paramref name="probability"/>/256（为 0 的概率）写一位。</summary>
    public void WriteBit(int probability, bool bit)
    {
        var split = 1 + (((_range - 1) * (uint)probability) >> 8);
        if (bit)
        {
            _bottom += split;
            _range -= split;
        }
        else
        {
            _range = split;
        }

        while (_range < 128)
        {
            _range <<= 1;
            if ((_bottom & (1u << 31)) != 0)
            {
                PropagateCarry();
            }

            _bottom <<= 1;
            if (--_bitCount == 0)
            {
                _output.Add((byte)(_bottom >> 24));
                _bottom &= (1 << 24) - 1;
                _bitCount = 8;
            }
        }
    }

    /// <summary>写一个高位在前的定长字段（概率 1/2）。</summary>
    public void WriteLiteral(int value, int bitCount)
    {
        for (var i = bitCount - 1; i >= 0; i--)
        {
            WriteBit(128, ((value >> i) & 1) != 0);
        }
    }

    /// <summary>结束编码并返回全部字节（RFC 6386 第 7.3 节 flush_bool_encoder）。</summary>
    public byte[] Finish()
    {
        var c = _bitCount;
        var v = _bottom;
        if ((v & (1u << (32 - c))) != 0)
        {
            PropagateCarry();
        }

        v <<= c & 7;
        c >>= 3;
        while (--c >= 0)
        {
            v <<= 8;
        }

        for (var i = 0; i < 4; i++)
        {
            _output.Add((byte)(v >> 24));
            v <<= 8;
        }

        return [.. _output];
    }

    private void PropagateCarry()
    {
        var i = _output.Count - 1;
        while (i >= 0 && _output[i] == 0xFF)
        {
            _output[i] = 0;
            i--;
        }

        if (i >= 0)
        {
            _output[i]++;
        }
    }
}
