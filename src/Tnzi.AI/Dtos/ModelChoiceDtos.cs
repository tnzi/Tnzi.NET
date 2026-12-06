namespace Tnzi.AI.Dtos;

/// <summary>
/// 一个模型设置的候选：模型清单，以及设置留空时实际用的模型（好让选择器在「默认」那一项下也能给出它的推理强度）。
/// </summary>
public class ModelChoicesDto
{
    /// <summary>候选模型。</summary>
    public List<ModelChoiceOptionDto> Models { get; set; } = [];

    /// <summary>
    /// 设置留空时用的模型（<c>Utility</c>：默认提供商的默认模型）；null = 不知道（<c>Chat</c> 的默认模型按用户而定）。
    /// </summary>
    public string? DefaultModelId { get; set; }
}

/// <summary>
/// 模型选择器里的一项：一个模型和它可选的推理强度（前端 <c>ModelChoiceOption</c> 的形状）。
/// </summary>
public class ModelChoiceOptionDto
{
    /// <summary>模型 id，选中后原样存进设置。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>显示名；null 时显示 <see cref="Id"/>。</summary>
    public string? DisplayName { get; set; }

    /// <summary>名字下面的一行说明；可能为 null。</summary>
    public string? Description { get; set; }

    /// <summary>这个模型可选的推理强度（按显示次序）；空 = 不提供强度选择。</summary>
    public List<string> Efforts { get; set; } = [];

    /// <summary>模型的默认强度，是 <see cref="Efforts"/> 之一；null = 不标注。</summary>
    public string? DefaultEffort { get; set; }
}
