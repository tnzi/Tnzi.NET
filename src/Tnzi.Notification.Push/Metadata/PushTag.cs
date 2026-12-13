using System.Text.RegularExpressions;

namespace Tnzi.Notification.Push.Metadata;

/// <summary>
/// 推送标签（稳定的通知 id）的规则：设备上同一标签的通知只留一条，撤回也按它找。
/// </summary>
/// <remarks>
/// <para>
/// ★ <b>上限 64、字符集 <c>[A-Za-z0-9._:-]</c>，都是被下游定死的。</b>标签会写进 APNs 的
/// <c>apns-collapse-id</c>，那个头的上限是 64 字节，超出时 APNs 拒收整条推送；字符集限制在 ASCII 里，
/// 字节数与字符数才相等。逗号、引号、空白也不在其中：读到的标签随推送数据下发
/// （<see cref="PushDataKeys.ReadTags"/>），客户端不需要处理转义。GUID、雪花 id、
/// <c>thread:42</c> 这类形状都放得下。
/// </para>
/// <para>
/// ★ 校验在入口做，不合法就拒绝，不截断：截断后的两个标签可能撞成同一个，
/// 一条通知的撤回会把另一条也关掉，而两边的结果都是成功的。
/// </para>
/// </remarks>
public static partial class PushTag
{
    /// <summary>标签的最大长度（字符数，等于字节数）。</summary>
    public const int MaxLength = 64;

    [GeneratedRegex("^[A-Za-z0-9._:-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Allowed();

    /// <summary>判断一个标签是否合法；不合法时给出一条带上被拒值的原因。</summary>
    /// <param name="tag">要判断的标签。</param>
    /// <param name="failureReason">不合法时的原因，合法时为 <see langword="null"/>。</param>
    /// <returns>合法返回 <see langword="true"/>。</returns>
    public static bool TryValidate(string? tag, out string? failureReason)
    {
        if (string.IsNullOrEmpty(tag))
        {
            failureReason = "Push tag is required.";
            return false;
        }

        if (tag.Length > MaxLength)
        {
            failureReason = $"Push tag '{tag}' exceeds {MaxLength} characters (the APNs collapse-id limit).";
            return false;
        }

        if (!Allowed().IsMatch(tag))
        {
            failureReason = $"Push tag '{tag}' contains characters outside [A-Za-z0-9._:-].";
            return false;
        }

        failureReason = null;
        return true;
    }
}
