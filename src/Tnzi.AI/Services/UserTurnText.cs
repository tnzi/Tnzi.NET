namespace Tnzi.AI.Services;

/// <summary>
/// 本轮用户输入里「模型实际收到的文本」的规则：内容块非空时只读内容块里的文本块，否则读 Message。
/// </summary>
/// <remarks>
/// 内建引擎的守卫、历史落库、上下文检索（经引擎的 <c>UserTurn</c>）与执行路由门面交给外部 CLI 的提示文本都按这一条取，
/// 与模型收到的内容同源：Message 填一句无害的话、恶意文本放进内容块时，评估与记录的仍是模型收到的那段。
/// </remarks>
internal static class UserTurnText
{
    private const string PartSeparator = "\n";

    /// <summary>
    /// 模型会收到的用户文本：内容块非空时是其中全部文本块（按出现顺序换行拼接），否则是 Message。
    /// </summary>
    internal static string TextOf(string? message, IReadOnlyList<ContentPartDto>? parts)
    {
        if (parts is not { Count: > 0 })
        {
            return message ?? string.Empty;
        }

        return string.Join(PartSeparator, TextPartsOf(parts).Select(p => p.Text));
    }

    /// <summary>
    /// 用守卫改写后的文本替换内容块里的文本，返回新列表（原列表与其中的块都不修改）。
    /// </summary>
    /// <remarks>
    /// 只有一个文本块时原位替换。多个文本块时改写结果是对拼接文本整体算出来的，无法逐块对回去，
    /// 于是把所有文本块合并成一个、放在第一个文本块的位置，图片与文件块保持原顺序。
    /// 模型收到的文本与守卫放行的文本逐字一致，代价只是文本块被合并。
    /// </remarks>
    internal static List<ContentPartDto> WithText(IReadOnlyList<ContentPartDto> parts, string text)
    {
        Check.NotNull(parts);
        Check.NotNull(text);

        var result = new List<ContentPartDto>(parts.Count + 1);
        var textPlaced = false;
        foreach (var part in parts)
        {
            if (part is not TextContentPartDto textPart || string.IsNullOrWhiteSpace(textPart.Text))
            {
                result.Add(part);
                continue;
            }

            if (!textPlaced)
            {
                result.Add(new TextContentPartDto { Text = text });
                textPlaced = true;
            }
        }

        if (!textPlaced && !string.IsNullOrEmpty(text))
        {
            result.Insert(0, new TextContentPartDto { Text = text });
        }

        return result;
    }

    // 与 BuildChatMessageAsync 一致：空白文本块不进模型
    private static IEnumerable<TextContentPartDto> TextPartsOf(IReadOnlyList<ContentPartDto> parts)
        => parts.OfType<TextContentPartDto>().Where(p => !string.IsNullOrWhiteSpace(p.Text));
}
