namespace Tnzi.Imaging.Raster.Codecs.Gif;

/// <summary>
/// 从 GIF 的数据子块链里按最低位优先读出变长 LZW 码（GIF89a 规范第 15 节与附录 F）。
/// </summary>
/// <remarks>
/// 子块是「长度字节 + 那么多数据」，长度 0 结束整条链。子块长度跑出文件末尾、链没有结束符、数据在结束码之前用完，
/// 都只是「读不到下一个码」：解码器据此停下，没写到的像素保持透明。每读一个字节位置严格前进，所以读取次数不超过输入长度。
/// </remarks>
internal ref struct GifCodeReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _position;
    private int _blockRemaining;
    private uint _bits;
    private int _bitCount;
    private bool _ended;

    /// <summary>
    /// 从子块链的第一个长度字节开始读。
    /// </summary>
    public GifCodeReader(ReadOnlySpan<byte> data, int position)
    {
        _data = data;
        _position = position;
        _blockRemaining = 0;
        _bits = 0;
        _bitCount = 0;
        _ended = false;
    }

    /// <summary>
    /// 读一个 <paramref name="size"/> 位的码（最多 12 位）。
    /// </summary>
    /// <returns>数据已经用完时为 false。</returns>
    public bool TryRead(int size, out int code)
    {
        while (_bitCount < size)
        {
            if (!TryReadByte(out var next))
            {
                code = 0;
                return false;
            }

            _bits |= (uint)next << _bitCount;
            _bitCount += 8;
        }

        code = (int)(_bits & ((1u << size) - 1));
        _bits >>= size;
        _bitCount -= size;
        return true;
    }

    private bool TryReadByte(out byte value)
    {
        value = 0;
        if (_ended)
        {
            return false;
        }

        if (_blockRemaining == 0)
        {
            if (_position >= _data.Length || _data[_position] == 0)
            {
                _ended = true;
                return false;
            }

            _blockRemaining = _data[_position++];
        }

        if (_position >= _data.Length)
        {
            _ended = true;
            return false;
        }

        value = _data[_position++];
        _blockRemaining--;
        return true;
    }
}
