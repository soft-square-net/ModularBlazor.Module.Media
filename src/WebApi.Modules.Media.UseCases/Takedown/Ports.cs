using System.Text.Json;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

/// <summary>How Storage answered a call Media made.</summary>
public enum StorageCallStatus { Done, Forbidden, NotFound, Invalid, Conflict }

/// <summary>Storage's answer to a withdrawal: the status, its own explanation when refused, and its time when done.</summary>
public sealed record StorageCall(StorageCallStatus Status, string? Detail = null, DateTimeOffset? At = null);

/// <summary>
/// One withdrawal as Storage lists it (<c>GET /items/{id}/withdrawals</c>); <see cref="Version"/> null: the whole file.
/// <see cref="Note"/> is only given to callers Storage lets read it (a legal note needs <c>storage.legal-holds</c>).
/// </summary>
public sealed record StorageWithdrawal(int? Version, WithdrawalReason Reason, string? Note, string? By, DateTimeOffset At, DateTimeOffset? ReinstatedAt);

/// <summary>A hold on a file (<c>GET /items/{id}/holds</c>): who keeps it, for what, and which version.</summary>
public sealed record StorageHold(int? FileVersion, string Owner, string Reference);

/// <summary>A file version Storage keeps.</summary>
public sealed record StorageVersion(int Number);

/// <summary>
/// Storage's takedown routes (the MD3 contract), as the caller; with no caller (the expiry job), as Media's own service
/// client (<c>Media:ServiceClientId</c>). Reads answer null when Storage refuses or does not know the file; every method
/// throws <see cref="Media.ModuleUnavailableException"/> when Storage does not answer.
/// </summary>
public interface IStorageWithdrawals
{
    /// <summary><c>POST /items/{id}/withdraw</c>; <paramref name="version"/> null: the whole file.</summary>
    Task<StorageCall> WithdrawAsync(Guid fileId, int? version, WithdrawalReason reason, string? note, CancellationToken ct);

    /// <summary><c>GET /items/{id}/withdrawals</c>.</summary>
    Task<IReadOnlyList<StorageWithdrawal>?> ListAsync(Guid fileId, CancellationToken ct);

    /// <summary><c>GET /items/{id}/holds</c>: with <c>owner=content</c>, the published posts that use the file.</summary>
    Task<IReadOnlyList<StorageHold>?> HoldsAsync(Guid fileId, CancellationToken ct);

    /// <summary>The versions of the file (<c>GET /items/{id}</c>).</summary>
    Task<IReadOnlyList<StorageVersion>?> VersionsAsync(Guid fileId, CancellationToken ct);
}

/// <summary>
/// A post as Content serves it to someone who may read it (<c>GET /api/content/posts/{id}</c>): its title, state, and
/// the working document and translations the publish check looks through for files.
/// </summary>
public sealed record SourcePost(string? Title, string? State, JsonElement Document, JsonElement Translations);

/// <summary>Reads a post from Content, as the caller; null when it cannot be read.</summary>
public interface IPostSource
{
    Task<SourcePost?> GetAsync(string postId, CancellationToken ct);
}
