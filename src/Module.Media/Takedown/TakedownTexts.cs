using Microsoft.Extensions.Localization;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Takedown;

/// <summary>How withdrawals read in the client (through the module's texts, ar/en): badges, reasons, version names.</summary>
public static class TakedownTexts
{
    /// <summary>A file's takedown status; "nothing withdrawn, nothing allowed" when the server sent none (an older Media).</summary>
    public static MediaTakedownDto Of(MediaDto file) => file.Takedown ?? new MediaTakedownDto();

    /// <summary>The badge a result shows: its text and class, or null when nothing of the file is withdrawn.</summary>
    public static (string Text, string Class)? Badge(IStringLocalizer l, MediaDto file)
    {
        var t = Of(file);
        if (t.Withdrawn) return (l["Withdrawn"], "md-chip--error");
        if (t.CurrentVersionWithdrawn) return (l["Current version withdrawn"], "md-chip--error");
        return t.Versions.Count > 0 ? (l["An older version withdrawn"], "md-chip--warn") : null;
    }

    public static string Reason(IStringLocalizer l, string? reason) => reason?.ToLowerInvariant() switch
    {
        "legal" => l["Legal reasons"],
        "rights" => l["Rights reasons"],
        "editorial" => l["Editorial reasons"],
        _ => l["Not recorded"],
    };

    public static string Version(IStringLocalizer l, int? version) =>
        version is { } v ? l["Version {0}", v] : l["The whole file"];
}
