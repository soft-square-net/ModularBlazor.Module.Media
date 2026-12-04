using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Media;

/// <summary>
/// A Storage file as the caller may see it: its facts and the caller's rights (Storage's <c>StorageRights</c>), its
/// current version, its virus check ("Clean", "Pending", "Infected", ...), its public address relative to the gateway
/// when it is in a public folder, and a short-lived thumbnail link when it has one.
/// </summary>
public sealed record StorageFile(FileFacts Facts, bool IsFile, int Rights)
{
    public int FileVersion { get; init; }
    public string? Scan { get; init; }
    public string? PublicPath { get; init; }
    public string? ThumbnailUrl { get; init; }

    public const int ReadExtendedAttributes = 0x8;
    public const int WriteExtendedAttributes = 0x10;

    /// <summary>May see the file's keywords and descriptions.</summary>
    public bool CanRead => IsFile && (Rights & ReadExtendedAttributes) != 0;

    /// <summary>May change them.</summary>
    public bool CanEdit => IsFile && (Rights & WriteExtendedAttributes) != 0;
}

/// <summary>
/// Storage, as the caller (their token and tenant, through the gateway): the files among <paramref name="ids"/> the
/// caller can reach, with their rights. Files the caller cannot reach are left out. Throws
/// <see cref="ModuleUnavailableException"/> when Storage does not answer.
/// </summary>
public interface IStorageFiles
{
    Task<IReadOnlyList<StorageFile>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

/// <summary>A Keywords concept's names.</summary>
public sealed record ConceptNames(int Id, string? NameAr, string? NameEn);

/// <summary>Module.Keywords, as the caller.</summary>
public interface IConceptDirectory
{
    /// <summary>The concepts with these ids and their Arabic and English names; unknown ids are left out.</summary>
    Task<IReadOnlyList<ConceptNames>> NamesAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>The ids of the concepts a query names (any label or synonym, in any language); empty when Keywords is not there.</summary>
    Task<IReadOnlyList<int>> MatchAsync(string query, int take, CancellationToken ct);
}

/// <summary>Another module did not answer (or answered something unexpected).</summary>
public sealed class ModuleUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
