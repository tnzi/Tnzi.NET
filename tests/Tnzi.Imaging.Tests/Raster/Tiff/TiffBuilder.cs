using System.Buffers.Binary;

namespace Tnzi.Imaging.Tests;

/// <summary>
/// 手工拼一个经典 TIFF：文件头、一段数据区、一个 IFD。回归测试用它造出各种畸形的文件头与字段。
/// </summary>
/// <remarks>
/// 布局固定为「8 字节文件头 → 数据区（<see cref="Append"/> 追加，返回绝对偏移）→ IFD → 放不进条目的字段值」。
/// <see cref="Raw"/> 写一个原样的条目（类型、个数、取值或偏移都由调用方给），用来造越界与自相矛盾的字段。
/// </remarks>
internal sealed class TiffBuilder
{
    private const int HeaderLength = 8;
    private const int EntrySize = 12;

    private readonly List<byte> _payload = [];
    private readonly List<Entry> _entries = [];

    public TiffBuilder(bool bigEndian = false)
    {
        BigEndian = bigEndian;
    }

    public bool BigEndian { get; }

    /// <summary>下一个 IFD 的偏移（默认 0，即没有下一页）。</summary>
    public uint NextIfdOffset { get; set; }

    /// <summary>追加一段数据，返回它在文件里的偏移。</summary>
    public uint Append(ReadOnlySpan<byte> bytes)
    {
        var offset = (uint)(HeaderLength + _payload.Count);
        _payload.AddRange(bytes.ToArray());
        return offset;
    }

    /// <summary>SHORT 字段。</summary>
    public TiffBuilder Short(ushort tag, params uint[] values) => Add(tag, 3, values);

    /// <summary>LONG 字段。</summary>
    public TiffBuilder Long(ushort tag, params uint[] values) => Add(tag, 4, values);

    /// <summary>原样的条目：类型、个数与最后四个字节都由调用方决定，不做任何检查。</summary>
    public TiffBuilder Raw(ushort tag, ushort type, uint count, uint valueOrOffset)
    {
        _entries.Add(new Entry(tag, type, [], count, valueOrOffset));
        return this;
    }

    /// <summary>
    /// 生成文件。
    /// </summary>
    /// <param name="declaredEntryCount">IFD 头里写的条目数；null 时写实际条目数。</param>
    public byte[] Build(int? declaredEntryCount = null)
    {
        var payloadLength = _payload.Count + (_payload.Count & 1);
        var ifdOffset = HeaderLength + payloadLength;
        var ifdLength = 2 + (_entries.Count * EntrySize) + 4;
        var extraOffset = ifdOffset + ifdLength;

        var extra = new List<byte>();
        var file = new byte[extraOffset];

        file[0] = file[1] = BigEndian ? (byte)'M' : (byte)'I';
        WriteUInt16(file, 2, 42);
        WriteUInt32(file, 4, (uint)ifdOffset);
        _payload.CopyTo(file, HeaderLength);

        WriteUInt16(file, ifdOffset, (ushort)(declaredEntryCount ?? _entries.Count));
        var position = ifdOffset + 2;
        foreach (var entry in _entries.OrderBy(e => e.Tag))
        {
            WriteUInt16(file, position, entry.Tag);
            WriteUInt16(file, position + 2, entry.Type);
            if (entry.RawCount is { } rawCount)
            {
                WriteUInt32(file, position + 4, rawCount);
                WriteUInt32(file, position + 8, entry.RawValue);
            }
            else
            {
                WriteUInt32(file, position + 4, (uint)entry.Values.Length);
                var bytes = Encode(entry.Type, entry.Values);
                if (bytes.Length <= 4)
                {
                    bytes.CopyTo(file, position + 8);
                }
                else
                {
                    WriteUInt32(file, position + 8, (uint)(extraOffset + extra.Count));
                    extra.AddRange(bytes);
                    if ((extra.Count & 1) == 1)
                    {
                        extra.Add(0);
                    }
                }
            }

            position += EntrySize;
        }

        WriteUInt32(file, position, NextIfdOffset);
        return [.. file, .. extra];
    }

    private TiffBuilder Add(ushort tag, ushort type, uint[] values)
    {
        _entries.Add(new Entry(tag, type, values, null, 0));
        return this;
    }

    private byte[] Encode(ushort type, uint[] values)
    {
        var size = type == 3 ? 2 : 4;
        var bytes = new byte[values.Length * size];
        for (var i = 0; i < values.Length; i++)
        {
            if (size == 2)
            {
                WriteUInt16(bytes, i * 2, (ushort)values[i]);
            }
            else
            {
                WriteUInt32(bytes, i * 4, values[i]);
            }
        }

        return bytes;
    }

    private void WriteUInt16(byte[] target, int offset, ushort value)
    {
        if (BigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(target.AsSpan(offset), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target.AsSpan(offset), value);
        }
    }

    private void WriteUInt32(byte[] target, int offset, uint value)
    {
        if (BigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(target.AsSpan(offset), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target.AsSpan(offset), value);
        }
    }

    private sealed record Entry(ushort Tag, ushort Type, uint[] Values, uint? RawCount, uint RawValue);
}
