namespace Tnzi.Imaging.Raster.Codecs.WebP;

/// <summary>
/// 编码端的 LZ77 匹配：以相邻两个像素做哈希，沿有界的哈希链找最长匹配，贪心地切分成字面量与复制。
/// </summary>
/// <remarks>
/// 哈希链每个位置最多看 <see cref="MaxChainSteps"/> 个候选，每次比较最多 <see cref="MaxLength"/> 个像素，
/// 匹配成功就跳过整段，所以总工作量是像素数的常数倍。
/// </remarks>
internal static class Vp8LBackwardReferences
{
    /// <summary>一次复制的最大长度（RFC 9649 第 3.6.2.2 节：4096）。</summary>
    public const int MaxLength = 4096;

    /// <summary>最远的复制距离：距离码 = 距离 + 120，不能超过 40 个距离前缀码能表示的 1048576。</summary>
    public const int MaxDistance = (1 << 20) - Vp8LDistanceMap.SpecialCodeCount;

    /// <summary>值得写成复制的最短匹配（更短的写字面量更省）。</summary>
    private const int MinLength = 3;

    /// <summary>每个位置沿哈希链查看的候选数。</summary>
    private const int MaxChainSteps = 32;

    private const int MaxHashBits = 18;
    private const int MinHashBits = 8;
    private const uint SecondHashMultiplier = 0x9E3779B1u;

    /// <summary>
    /// 把一幅图切成记号序列。
    /// </summary>
    /// <param name="argb">像素（按行）。</param>
    /// <param name="width">图像宽度（距离码的换算要用）。</param>
    public static List<Vp8LToken> Find(uint[] argb, int width)
    {
        var count = argb.Length;
        var tokens = new List<Vp8LToken>(Math.Max(16, count / 4));
        var hashBits = Math.Clamp(BitOperations.Log2((uint)Math.Max(1, count)) + 1, MinHashBits, MaxHashBits);
        var heads = new int[1 << hashBits];
        Array.Fill(heads, -1);
        var chain = new int[count];
        var shift = 32 - hashBits;

        var position = 0;
        while (position < count)
        {
            var (length, distance) = FindLongestMatch(argb, position, heads, chain, shift);
            if (length >= MinLength)
            {
                tokens.Add(new Vp8LToken(length, Vp8LDistanceMap.ToCode(distance, width)));
                for (var i = 0; i < length; i++)
                {
                    Insert(argb, position + i, heads, chain, shift);
                }

                position += length;
            }
            else
            {
                tokens.Add(Vp8LToken.Literal);
                Insert(argb, position, heads, chain, shift);
                position++;
            }
        }

        return tokens;
    }

    private static (int Length, int Distance) FindLongestMatch(uint[] argb, int position, int[] heads, int[] chain, int shift)
    {
        var limit = Math.Min(MaxLength, argb.Length - position);
        if (limit < MinLength)
        {
            return (0, 0);
        }

        var bestLength = 0;
        var bestDistance = 0;
        var candidate = heads[Hash(argb[position], argb[position + 1], shift)];
        for (var step = 0; step < MaxChainSteps && candidate >= 0; step++)
        {
            var distance = position - candidate;
            if (distance > MaxDistance)
            {
                break;
            }

            // 先比最长匹配之后的那个像素：比不过当前最好结果的候选不必逐个比较
            if (argb[candidate + bestLength] == argb[position + bestLength])
            {
                var length = 0;
                while (length < limit && argb[candidate + length] == argb[position + length])
                {
                    length++;
                }

                if (length > bestLength)
                {
                    bestLength = length;
                    bestDistance = distance;
                    if (length == limit)
                    {
                        break;
                    }
                }
            }

            candidate = chain[candidate];
        }

        return (bestLength, bestDistance);
    }

    private static void Insert(uint[] argb, int position, int[] heads, int[] chain, int shift)
    {
        if (position + 1 >= argb.Length)
        {
            return;
        }

        var hash = Hash(argb[position], argb[position + 1], shift);
        chain[position] = heads[hash];
        heads[hash] = position;
    }

    private static int Hash(uint first, uint second, int shift) =>
        (int)(((first * Vp8LPixel.ColorCacheMultiplier) ^ (second * SecondHashMultiplier)) >> shift);
}
