namespace Tnzi.AI.Metadata;

/// <summary>
/// 一行用量由谁计量、由谁付费。
/// </summary>
/// <remarks>
/// 只有 <see cref="Platform"/> 的用量花的是平台的钱：它有成本、进用户的用量窗口与预算。
/// 另外两种是用户自己付费的调用（例如外部 CLI 用用户自己的订阅登录或 API key 跑的一轮）：照样记下 token，
/// 供用户看自己在各项目、各对话上的用量分布，但不带成本，不进平台的用量窗口与预算。
/// </remarks>
public enum UsageMeteringSource
{
    /// <summary>平台付费：计成本、进用量窗口与预算。</summary>
    Platform = 0,

    /// <summary>用户自己的订阅（如 CLI 的订阅登录）：只记 token，不计成本。</summary>
    Subscription = 1,

    /// <summary>用户自己的 API key：只记 token，不计成本。</summary>
    OwnKey = 2
}
