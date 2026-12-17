using System.Security.Cryptography;

namespace Server.Game;

internal static class Derangement
{
    /// <summary>
    /// 產生隨機錯排：第 i 位玩家分配到 <c>names[result[i]]</c>，且保證 <c>result[i] != i</c>。
    /// 若有人出了相同的名字，會盡可能讓大家也不會抽到與自己所出「同名」的題目；
    /// 只有在同名題目超過半數、數學上無法避開時才允許。
    /// </summary>
    public static int[] Create(IReadOnlyList<string> names)
    {
        if (names.Count < 2)
        {
            throw new ArgumentException("錯排至少需要 2 個項目。", nameof(names));
        }

        var comparer = StringComparer.OrdinalIgnoreCase;
        var canAvoidSameName = names.GroupBy(n => n, comparer).Max(g => g.Count()) * 2 <= names.Count;
        var order = Enumerable.Range(0, names.Count).ToArray();

        // 洗到合格為止，讓每一種合法排列的機率相同；一般情況平均約 e（2.7）次。
        do
        {
            RandomNumberGenerator.Shuffle(order.AsSpan());
        }
        while (order.Where((from, to) =>
            from == to || (canAvoidSameName && comparer.Equals(names[from], names[to]))).Any());

        return order;
    }
}
