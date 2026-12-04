using System.Globalization;
using System.Text;

namespace soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

/// <summary>
/// Folds text for search the way Module.Keywords does (its <c>TextKey</c>), so a query matches however people type it:
/// lower case, no accents or Arabic diacritics (harakat, shadda, sukun) or tatweel, every alef form (أ إ آ ٱ) as ا, alef
/// maqsura (ى) as ي, Arabic-Indic and Persian digits as 0-9, punctuation and whitespace as single spaces. Ta marbuta
/// and ha stay apart (folding them merges different words).
/// </summary>
public static class SearchText
{
    public static string Fold(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var key = new StringBuilder(decomposed.Length);
        var space = false;
        foreach (var raw in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(raw);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark) continue;
            if (raw == 'ـ') continue;
            var c = raw switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' => 'ي',
                >= '٠' and <= '٩' => (char)('0' + (raw - '٠')),
                >= '۰' and <= '۹' => (char)('0' + (raw - '۰')),
                _ => raw
            };
            if (char.IsLetterOrDigit(c))
            {
                if (space && key.Length > 0) key.Append(' ');
                space = false;
                key.Append(char.ToLowerInvariant(c));
            }
            else space = true;
        }
        return key.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The folded parts, separated by " | " so a phrase never matches across two fields, cut at <paramref name="max"/>.</summary>
    public static string Key(IEnumerable<string?> parts, int max)
    {
        var key = string.Join(" | ", parts.Select(Fold).Where(p => p.Length > 0).Distinct(StringComparer.Ordinal));
        return key.Length <= max ? key : key[..max];
    }

    /// <summary>The words of a query, folded (each must appear in the key).</summary>
    public static IReadOnlyList<string> Words(string? query) =>
        Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).Take(8).ToList();
}
