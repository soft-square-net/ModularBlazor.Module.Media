namespace soft.square.net.WebApi.Modules.Media.UseCases;

/// <summary>Module settings (section <c>Media</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class MediaOptions
{
    /// <summary>The largest page a search returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>
    /// The gateway's internal address, where Media calls Storage (<c>/api/storage/items/batch</c>) and Keywords
    /// (<c>/api/keywords/concepts</c>) as the caller.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "http://localhost:5080";

    /// <summary>How many concepts a search query may stand for (Keywords' matches for the words typed).</summary>
    public int MaxExpandedConcepts { get; set; } = 20;

    /// <summary>How many days before their expiry a file's rights count as "expiring" (search filter, badges).</summary>
    public int RightsWarningDays { get; set; } = 30;
}
