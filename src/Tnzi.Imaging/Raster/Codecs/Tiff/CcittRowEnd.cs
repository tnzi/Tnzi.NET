namespace Tnzi.Imaging.Raster.Codecs.Tiff;

/// <summary>
/// 传真解码一行之后的结果。
/// </summary>
internal enum CcittRowEnd
{
    /// <summary>这一行恰好解满行宽。</summary>
    Complete,

    /// <summary>行宽没满就遇到了 EOL（T.4 的下一行，或 T.6 的块结束标记 EOFB）；剩下的像素是白色。</summary>
    EndOfLine,

    /// <summary>数据用完了；这一行剩下的像素以及之后所有行都是白色。</summary>
    EndOfData,

    /// <summary>
    /// 这一行越过了行宽（游程或垂直模式的 a1 落到行尾之外）：越界的那个游程 / 变化被丢掉，剩下的像素是白色，
    /// 下一行照常解码（libtiff 报「Line length mismatch」后同样继续）。
    /// </summary>
    LineTooLong,

    /// <summary>
    /// 遇到无效的码字（或不支持的非压缩模式扩展码）：这一行剩下的像素是白色。
    /// T.4 在下一个 EOL 处重新同步，改进霍夫曼从下一个字节边界继续，T.6 从当前位置继续解下一行（与 libtiff 一致）。
    /// </summary>
    Damaged
}
