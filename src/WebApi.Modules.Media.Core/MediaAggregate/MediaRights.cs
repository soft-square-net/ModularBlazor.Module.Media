using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

/// <summary>
/// Under what terms a file may be used. <see cref="Unknown"/> is the default (nobody recorded it): every item described
/// before rights existed starts there.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<RightsLicence>))]
public enum RightsLicence
{
    Unknown,
    /// <summary>Made by the organisation's own staff (it holds the rights).</summary>
    Own,
    /// <summary>From a news or photo agency under the organisation's subscription.</summary>
    Agency,
    /// <summary>Creative Commons Attribution.</summary>
    CcBy,
    /// <summary>Creative Commons Attribution-ShareAlike.</summary>
    CcBySa,
    /// <summary>No rights reserved (public domain or CC0).</summary>
    PublicDomain,
    /// <summary>Bought or licensed for a use, a period or a number of publications (see the note and restrictions).</summary>
    Licensed,
    /// <summary>Anything else: the note says what.</summary>
    Other
}

/// <summary>
/// Where a file's rights stand at a moment (computed, never stored), in the order they are checked:
/// <see cref="Expired"/> (the expiry has passed), <see cref="NotYetValid"/> (the rights start later),
/// <see cref="Expiring"/> (they end within the warning period), <see cref="Unknown"/> (no licence recorded),
/// else <see cref="Valid"/>.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<RightsState>))]
public enum RightsState
{
    Unknown,
    Valid,
    Expiring,
    Expired,
    NotYetValid
}

/// <summary>A file's rights as a rights manager saves them (every text optional; dates are instants).</summary>
public sealed record MediaRightsValues(
    RightsLicence Licence,
    string? LicenceNote = null,
    string? Holder = null,
    string? Source = null,
    bool? CreditRequired = null,
    string? Restrictions = null,
    DateTimeOffset? ValidFrom = null,
    DateTimeOffset? ExpiresAt = null);

/// <summary>The rules of a media item's rights: limits, the state at a moment, and what changed.</summary>
public static class MediaRights
{
    public const int LicenceNoteLength = 500;
    public const int HolderLength = 200;
    public const int SourceLength = 200;
    public const int RestrictionsLength = 2000;

    /// <summary>
    /// The state at <paramref name="now"/>; <paramref name="warning"/> is how long before the expiry it counts as
    /// <see cref="RightsState.Expiring"/>. <paramref name="expiresAt"/> is the first instant the file may no longer be used.
    /// </summary>
    public static RightsState StateAt(RightsLicence licence, DateTimeOffset? validFrom, DateTimeOffset? expiresAt, DateTimeOffset now, TimeSpan warning)
    {
        if (expiresAt is { } end && end <= now) return RightsState.Expired;
        if (validFrom is { } start && start > now) return RightsState.NotYetValid;
        if (expiresAt is { } soon && soon <= now + warning) return RightsState.Expiring;
        return licence == RightsLicence.Unknown ? RightsState.Unknown : RightsState.Valid;
    }

    public static RightsState StateAt(MediaItem item, DateTimeOffset now, TimeSpan warning) =>
        StateAt(item.Licence, item.RightsValidFrom, item.RightsExpireAt, now, warning);

    /// <summary>The values checked and trimmed (blank texts become null); throws <see cref="DomainException"/> when invalid.</summary>
    public static MediaRightsValues Checked(MediaRightsValues? values)
    {
        values ??= new MediaRightsValues(RightsLicence.Unknown);
        if (!Enum.IsDefined(values.Licence)) throw new DomainException("Choose a licence from the list.");
        if (values.ValidFrom is { } from && values.ExpiresAt is { } to && to <= from)
            throw new DomainException("The rights must end after they start.");
        return values with
        {
            LicenceNote = Text(values.LicenceNote, LicenceNoteLength, "A licence note"),
            Holder = Text(values.Holder, HolderLength, "A rights holder"),
            Source = Text(values.Source, SourceLength, "A source"),
            Restrictions = Text(values.Restrictions, RestrictionsLength, "Usage restrictions"),
        };
    }

    /// <summary>The history names of the fields that differ.</summary>
    public static IEnumerable<string> Differences(MediaRightsValues a, MediaRightsValues b)
    {
        if (a.Licence != b.Licence) yield return "licence";
        if (a.LicenceNote != b.LicenceNote) yield return "licence-note";
        if (a.Holder != b.Holder) yield return "rights-holder";
        if (a.Source != b.Source) yield return "rights-source";
        if (a.CreditRequired != b.CreditRequired) yield return "credit-required";
        if (a.Restrictions != b.Restrictions) yield return "restrictions";
        if (a.ValidFrom != b.ValidFrom) yield return "valid-from";
        if (a.ExpiresAt != b.ExpiresAt) yield return "expires";
    }

    /// <summary>The licence's name in Arabic or English (the details pane; the client has its own texts).</summary>
    public static string LicenceName(RightsLicence licence, string language)
    {
        var ar = language == "ar";
        return licence switch
        {
            RightsLicence.Own => ar ? "إنتاج خاص" : "Own work",
            RightsLicence.Agency => ar ? "وكالة" : "Agency",
            RightsLicence.CcBy => "CC BY",
            RightsLicence.CcBySa => "CC BY-SA",
            RightsLicence.PublicDomain => ar ? "ملكية عامة" : "Public domain",
            RightsLicence.Licensed => ar ? "مرخّص بعقد" : "Licensed",
            RightsLicence.Other => ar ? "أخرى" : "Other",
            _ => ar ? "غير معروف" : "Unknown",
        };
    }

    private static string? Text(string? value, int max, string what)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > max) throw new DomainException($"{what} is at most {max} characters.");
        return trimmed;
    }
}
