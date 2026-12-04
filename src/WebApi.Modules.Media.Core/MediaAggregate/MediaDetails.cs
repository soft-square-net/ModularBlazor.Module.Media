using System.Text.Json;

namespace soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

/// <summary>
/// The rows the Files explorer's details pane shows for a media item (Storage's <c>file-details</c> lookup convention:
/// <c>[{ label, value }]</c> in one language). Labels are fixed here in Arabic and English; a value missing in the
/// language falls back to the other language's.
/// </summary>
public static class MediaDetails
{
    private static readonly Dictionary<string, (string Ar, string En)> Labels = new()
    {
        ["description"] = ("الوصف", "Description"),
        ["alt"] = ("النص البديل", "Alt text"),
        ["caption"] = ("التعليق", "Caption"),
        ["credit"] = ("المصدر", "Credit"),
        ["keywords"] = ("الكلمات المفتاحية", "Keywords"),
    };

    public static IReadOnlyList<(string Label, string Value)> Rows(MediaItem item, string language)
    {
        var ar = language == "ar";
        string Label(string key) => ar ? Labels[key].Ar : Labels[key].En;
        var mine = item.TextIn(language);
        var other = item.TextIn(ar ? "en" : "ar");
        string? Pick(Func<MediaText, string?> field) => (mine is null ? null : field(mine)) ?? (other is null ? null : field(other));

        var rows = new List<(string, string)>();
        void Add(string key, string? value) { if (!string.IsNullOrWhiteSpace(value)) rows.Add((Label(key), value)); }
        Add("description", Pick(t => t.Description));
        Add("alt", Pick(t => t.AltText));
        Add("caption", Pick(t => t.Caption));
        Add("credit", Pick(t => t.Credit));
        Add("keywords", string.Join(ar ? "، " : ", ", item.Keywords.Select(k => k.NameIn(language))));
        return rows;
    }

    /// <summary>The rows as JSON, values shortened (with "…") so the whole fits in <paramref name="max"/> characters.</summary>
    public static string Json(MediaItem item, string language, int max)
    {
        var rows = Rows(item, language);
        for (var cut = 600; ; cut /= 2)
        {
            var json = JsonSerializer.Serialize(rows.Select(r => new { label = r.Label, value = Short(r.Value, cut) }));
            if (json.Length <= max || cut < 20) return json.Length <= max ? json : "[]";
        }
    }

    private static string Short(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
