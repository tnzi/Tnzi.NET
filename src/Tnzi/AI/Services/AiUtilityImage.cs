namespace Tnzi.AI.Services;

/// <summary>
/// 随 <see cref="IAiUtility.ExecuteWithImagesAsync"/> 的用户消息一起发给模型的一张图片：原始字节加媒体类型。
/// </summary>
/// <remarks>
/// 字节按原样发出（OpenAI 兼容端点上是 <c>data:&lt;媒体类型&gt;;base64,…</c> 数据 URL），实现不缩放、不转码。
/// 尺寸与张数的上限属于提供商而不是框架，超出时那次调用以 4xx 失败、返回 <see langword="null"/>，
/// 所以调用方在交进来之前自己控制好（见 <see cref="IAiUtility.ExecuteWithImagesAsync"/> 的说明）。
/// <para>
/// <see cref="ToString"/> 只输出媒体类型与字节数，图片内容不会因为被格式化进日志而泄出。
/// </para>
/// </remarks>
[ExperimentalApi(Reason = "AI abstractions are evolving")]
public sealed partial class AiUtilityImage
{
    /// <summary>
    /// 支持的媒体类型：<c>image/png</c>、<c>image/jpeg</c>、<c>image/gif</c>、<c>image/webp</c>。
    /// </summary>
    /// <remarks>
    /// 这是 OpenAI 与 Anthropic 都收的那一组，也是其他 OpenAI 兼容视觉模型普遍收的那一组；
    /// 别的格式（TIFF 传真、BMP）先转成 PNG 再交进来。GIF 只取第一帧。
    /// </remarks>
    public static IReadOnlySet<string> SupportedMediaTypes { get; } =
        new HashSet<string>(["image/png", "image/jpeg", "image/gif", "image/webp"], StringComparer.OrdinalIgnoreCase);

    /// <summary>创建一张图片；参数是否合法由 <see cref="GetValidationError"/> 判断，调用时才检查。</summary>
    /// <param name="data">图片的原始字节（不是 base64）。</param>
    /// <param name="mediaType">媒体类型，取 <see cref="SupportedMediaTypes"/> 之一。</param>
    public AiUtilityImage(ReadOnlyMemory<byte> data, string mediaType)
    {
        Data = data;
        MediaType = mediaType;
    }

    /// <summary>图片的原始字节。</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>媒体类型，如 <c>image/png</c>。</summary>
    public string MediaType { get; }

    /// <summary>一张 PNG 图片。</summary>
    public static AiUtilityImage Png(ReadOnlyMemory<byte> data) => new(data, "image/png");

    /// <summary>一张 JPEG 图片。</summary>
    public static AiUtilityImage Jpeg(ReadOnlyMemory<byte> data) => new(data, "image/jpeg");

    /// <summary>
    /// 不合法时返回原因（英文，可写进异常与日志，不含图片内容），合法时返回 <see langword="null"/>。
    /// </summary>
    public string? GetValidationError()
    {
        if (Data.IsEmpty)
        {
            return "image data is empty";
        }

        if (string.IsNullOrWhiteSpace(MediaType))
        {
            return "media type is missing";
        }

        return SupportedMediaTypes.Contains(MediaType.Trim())
            ? null
            : $"media type '{MediaType}' is not supported (use one of {string.Join(", ", SupportedMediaTypes)})";
    }

    /// <summary>
    /// 校验一次调用的图片列表：至少一张、没有 <see langword="null"/>、每张都合法。实现在发请求之前调用它，
    /// 让各实现对同一份输入给出同一个答案。
    /// </summary>
    /// <exception cref="ArgumentException">列表为空，或某张图片不合法（消息里带序号与原因）。</exception>
    /// <exception cref="ArgumentNullException"><paramref name="images"/> 为 <see langword="null"/>。</exception>
    public static void ThrowIfInvalid(IReadOnlyList<AiUtilityImage> images, [CallerArgumentExpression(nameof(images))] string? paramName = null)
    {
        ArgumentNullException.ThrowIfNull(images, paramName);
        if (images.Count == 0)
        {
            throw new ArgumentException("At least one image is required.", paramName);
        }

        for (var i = 0; i < images.Count; i++)
        {
            var error = images[i] is { } image ? image.GetValidationError() : "image is null";
            if (error != null)
            {
                throw new ArgumentException($"Image {i}: {error}.", paramName);
            }
        }
    }

    /// <summary>OpenAI 兼容请求里 <c>image_url.url</c> 的值：<c>data:&lt;媒体类型&gt;;base64,&lt;字节&gt;</c>。</summary>
    public string ToDataUrl() => "data:" + MediaType.Trim().ToLowerInvariant() + ";base64," + Convert.ToBase64String(Data.Span);

    /// <summary>
    /// 把 <paramref name="text"/> 里的数据 URL（<c>data:image/png;base64,…</c>）与 200 个字符以上不间断的 base64 串换成
    /// <c>&lt;redacted base64&gt;</c>。实现把提供商的错误文本写进日志之前调用它：出错的请求可能被原样回显，图片字节不该进日志。
    /// </summary>
    /// <remarks>
    /// 长串那一支兜住不带前缀回显的图片字节，且只认大写、小写、数字三类字符都出现的串（编码后的二进制必然如此）：
    /// 一长串同一个字母、一段纯数字这类普通文本原样保留。
    /// </remarks>
    public static string RedactEncodedData(string text)
        => string.IsNullOrEmpty(text) ? text : EncodedDataPattern().Replace(text, RedactMatch);

    private static string RedactMatch(Match match)
    {
        const string placeholder = "<redacted base64>";
        if (match.Value.StartsWith("data:", StringComparison.Ordinal))
        {
            return placeholder;
        }

        var span = match.ValueSpan;
        var looksEncoded = span.ContainsAnyInRange('a', 'z') && span.ContainsAnyInRange('A', 'Z') && span.ContainsAnyInRange('0', '9');
        return looksEncoded ? placeholder : match.Value;
    }

    [GeneratedRegex(@"data:[\w.+-]+/[\w.+-]+;base64,[A-Za-z0-9+/=_-]*|[A-Za-z0-9+/_-]{200,}={0,2}", RegexOptions.CultureInvariant)]
    private static partial Regex EncodedDataPattern();

    /// <inheritdoc />
    public override string ToString() => $"{nameof(AiUtilityImage)} {{ {MediaType}, {Data.Length} bytes }}";
}
