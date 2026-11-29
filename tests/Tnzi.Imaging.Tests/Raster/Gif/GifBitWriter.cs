namespace Tnzi.Imaging.Tests;

/// <summary>
/// 按最低位优先把变长码拼成字节（GIF 的 LZW 位序），测试里构造 LZW 数据用。
/// </summary>
internal sealed class GifBitWriter
{
    private readonly List<byte> _output = [];
    private int _accumulator;
    private int _count;

    public void Write(int code, int size)
    {
        _accumulator |= code << _count;
        _count += size;
        while (_count >= 8)
        {
            _output.Add((byte)_accumulator);
            _accumulator >>= 8;
            _count -= 8;
        }
    }

    public byte[] ToArray() => _count > 0 ? [.. _output, (byte)_accumulator] : [.. _output];
}
