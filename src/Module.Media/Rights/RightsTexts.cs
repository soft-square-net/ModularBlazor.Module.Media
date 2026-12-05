using System.Globalization;
using Microsoft.Extensions.Localization;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Rights;

/// <summary>
/// How rights read in the client: licence and state names (through the module's texts, ar/en), and the dates people
/// pick. People pick days: "valid from" is the start of that day and "valid until" the last day the file may be used,
/// stored as the start of the next day (the API's <c>expiresAt</c> is the first instant the file may no longer be used).
/// </summary>
public static class RightsTexts
{
    /// <summary>The licences in the order the list offers them (Unknown first: "not recorded").</summary>
    public static readonly RightsLicence[] Licences =
    [
        RightsLicence.Unknown, RightsLicence.Own, RightsLicence.Agency, RightsLicence.Licensed, RightsLicence.CcBy,
        RightsLicence.CcBySa, RightsLicence.PublicDomain, RightsLicence.Other,
    ];

    /// <summary>The states the search filter offers.</summary>
    public static readonly RightsState[] States =
        [RightsState.Expiring, RightsState.Expired, RightsState.NotYetValid, RightsState.Unknown, RightsState.Valid];

    public static string Licence(IStringLocalizer l, RightsLicence licence) => licence switch
    {
        RightsLicence.Own => l["Own work"],
        RightsLicence.Agency => l["Agency"],
        RightsLicence.CcBy => "CC BY",
        RightsLicence.CcBySa => "CC BY-SA",
        RightsLicence.PublicDomain => l["Public domain"],
        RightsLicence.Licensed => l["Licensed (contract)"],
        RightsLicence.Other => l["Other licence"],
        _ => l["Not recorded"],
    };

    public static string State(IStringLocalizer l, RightsState state) => state switch
    {
        RightsState.Valid => l["Rights valid"],
        RightsState.Expiring => l["Rights expiring"],
        RightsState.Expired => l["Rights expired"],
        RightsState.NotYetValid => l["Rights not yet valid"],
        _ => l["Rights unknown"],
    };

    /// <summary>The badge class: warning for expiring and not yet valid, error for expired, none otherwise.</summary>
    public static string? BadgeClass(RightsState state) => state switch
    {
        RightsState.Expired => "md-chip--error",
        RightsState.Expiring or RightsState.NotYetValid => "md-chip--warn",
        _ => null,
    };

    /// <summary>"Expires in 3 days" / "Expired 2 days ago" / "Last day today".</summary>
    public static string? DaysText(IStringLocalizer l, MediaRightsDto rights) => rights.DaysLeft switch
    {
        null => null,
        < 0 and var d => l["Ended {0} days ago", -d].Value,
        0 when rights.State == RightsState.Expired => l["Ended today"].Value,
        0 => l["Ends within a day"].Value,
        var d => l["Ends in {0} days", d].Value,
    };

    /// <summary>A file's rights; "unknown" when the server sent none (an older Media).</summary>
    public static MediaRightsDto Of(MediaDto file) =>
        file.Rights ?? new MediaRightsDto { Licence = RightsLicence.Unknown, State = RightsState.Unknown };

    /// <summary>The day a "valid from" instant falls on, in the user's time zone.</summary>
    public static DateTime? FromDay(DateTimeOffset? at) => at?.ToLocalTime().Date;

    /// <summary>The last day before an "expires at" instant, in the user's time zone.</summary>
    public static DateTime? UntilDay(DateTimeOffset? at)
    {
        if (at is not { } end) return null;
        var local = end.ToLocalTime();
        return local.TimeOfDay == TimeSpan.Zero ? local.Date.AddDays(-1) : local.Date;
    }

    public static DateTimeOffset? FromInstant(DateTime? day) => day is { } d ? Midnight(d.Date) : null;

    public static DateTimeOffset? UntilInstant(DateTime? day) => day is { } d ? Midnight(d.Date.AddDays(1)) : null;

    public static string Day(DateTime? day) => day?.ToString("d", CultureInfo.CurrentCulture) ?? "";

    private static DateTimeOffset Midnight(DateTime date) =>
        new(date, TimeZoneInfo.Local.GetUtcOffset(date));
}
