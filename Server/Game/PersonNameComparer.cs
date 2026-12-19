using System.Text;

namespace Server.Game;

/// <summary>
/// 比對人名：不分英文大小寫，並忽略空格與標點符號，全形英數字視同半形。
/// 例如「Albert Einstein」、「albert-einstein」與「ＡＬＢＥＲＴ．ＥＩＮＳＴＥＩＮ」視為同一人，
/// 「麥可·傑克森」與「麥可傑克森」也相同。
/// </summary>
internal sealed class PersonNameComparer : IEqualityComparer<string>
{
    public static readonly PersonNameComparer Instance = new();

    private PersonNameComparer()
    {
    }

    public bool Equals(string? x, string? y) =>
        x is null || y is null ? ReferenceEquals(x, y) : Key(x) == Key(y);

    public int GetHashCode(string name) => Key(name).GetHashCode(StringComparison.Ordinal);

    /// <summary>只保留文字與數字並轉成小寫；全是符號的名字則改用去除前後空白的原文比對。</summary>
    internal static string Key(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var rune in name.Normalize(NormalizationForm.FormKC).EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                builder.Append(Rune.ToLowerInvariant(rune).ToString());
            }
        }

        return builder.Length > 0 ? builder.ToString() : name.Trim().ToLowerInvariant();
    }
}
