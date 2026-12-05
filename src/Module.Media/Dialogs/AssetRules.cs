using System.Text.Json;
using soft.square.net.Module.Media.Rights;
using soft.square.net.Module.Media.Takedown;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Dialogs;

public enum AssetRefusal { None, Infected, NotChecked, NotAccepted, Withdrawn }

/// <summary>The asset picker's rules, the same as Storage's pick-files: what may be chosen, and the answer.</summary>
public static class AssetRules
{
    /// <summary>accept as a list (["image/*", ".pdf"]) or as the platform picker's string ("image/*,.pdf").</summary>
    public static List<string> AcceptList(JsonElement? accept)
    {
        IEnumerable<string?> values = accept switch
        {
            { ValueKind: JsonValueKind.Array } list => list.EnumerateArray()
                .Where(a => a.ValueKind == JsonValueKind.String).Select(a => a.GetString()),
            { ValueKind: JsonValueKind.String } text => (text.GetString() ?? "").Split(','),
            _ => [],
        };
        return [.. values.Select(a => a?.Trim() ?? "").Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The kinds to search when accept names only images, videos or audio ("image/*"); else null (all).</summary>
    public static List<MediaKind>? KindsOf(IReadOnlyList<string> accept)
    {
        if (accept.Count == 0) return null;
        var kinds = new HashSet<MediaKind>();
        foreach (var a in accept)
        {
            if (a.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) kinds.Add(MediaKind.Image);
            else if (a.StartsWith("video/", StringComparison.OrdinalIgnoreCase)) kinds.Add(MediaKind.Video);
            else if (a.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) kinds.Add(MediaKind.Audio);
            else return null; // an extension or another type: kinds cannot say it
        }
        return [.. kinds];
    }

    public static bool Accepted(MediaDto file, IReadOnlyList<string> accept)
    {
        if (accept.Count == 0) return true;
        var type = file.ContentType ?? "";
        foreach (var a in accept)
        {
            if (a.StartsWith('.') && file.FileName.EndsWith(a, StringComparison.OrdinalIgnoreCase)) return true;
            if (a.EndsWith("/*", StringComparison.Ordinal) && type.StartsWith(a[..^1], StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(a, type, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static AssetRefusal Refusal(MediaDto file, IReadOnlyList<string> accept) =>
        TakedownTexts.Of(file).CurrentVersionWithdrawn ? AssetRefusal.Withdrawn
        : string.Equals(file.Scan, "Infected", StringComparison.OrdinalIgnoreCase) ? AssetRefusal.Infected
        : !string.Equals(file.Scan, "Clean", StringComparison.OrdinalIgnoreCase) ? AssetRefusal.NotChecked
        : !Accepted(file, accept) ? AssetRefusal.NotAccepted
        : AssetRefusal.None;

    /// <summary>A file's public URL: the gateway plus Storage's public path, or null outside public folders.</summary>
    public static string? PublicUrl(MediaDto file, string gateway)
    {
        if (string.IsNullOrEmpty(file.PublicPath)) return null;
        if (!gateway.EndsWith('/')) gateway += "/";
        return gateway + file.PublicPath.TrimStart('/');
    }

    /// <summary>The answer, shaped like Storage's pick-files (ids, items, files) with files[].media added.</summary>
    public static object Result(IReadOnlyList<MediaDto> chosen, string gateway) => new
    {
        ids = chosen.Select(c => c.FileId.ToString()).ToArray(),
        items = chosen.Select(c =>
        {
            var url = PublicUrl(c, gateway);
            return new
            {
                id = c.FileId.ToString(),
                text = c.FileName,
                thumbnailUrl = url is not null && (c.ContentType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase) ? url : null,
                url,
            };
        }).ToArray(),
        files = chosen.Select(c => new
        {
            id = c.FileId.ToString(),
            name = c.FileName,
            size = c.Size,
            contentType = c.ContentType,
            version = c.FileVersion,
            folderId = c.FolderId?.ToString(),
            publicUrl = PublicUrl(c, gateway),
            media = new
            {
                texts = c.Texts.Select(t => new { language = t.Language, description = t.Description, altText = t.AltText, caption = t.Caption, credit = t.Credit }).ToArray(),
                keywords = c.Keywords.Select(k => new { id = k.ConceptId, nameAr = k.NameAr, nameEn = k.NameEn }).ToArray(),
                // The terms the file may be used under (state at the time it was picked); expiresAt: the first instant it may not.
                rights = new
                {
                    licence = RightsTexts.Of(c).Licence.ToString(),
                    holder = RightsTexts.Of(c).Holder,
                    source = RightsTexts.Of(c).Source,
                    creditRequired = RightsTexts.Of(c).CreditRequired,
                    restrictions = RightsTexts.Of(c).Restrictions,
                    validFrom = RightsTexts.Of(c).ValidFrom,
                    expiresAt = RightsTexts.Of(c).ExpiresAt,
                    state = RightsTexts.Of(c).State.ToString(),
                },
            },
        }).ToArray(),
    };
}
