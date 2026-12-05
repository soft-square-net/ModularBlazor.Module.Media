using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Media;

/// <summary>Adds a history row to the save under way (written with the change, never on its own).</summary>
public interface IMediaHistory
{
    void Add(MediaChange change);
}

internal static class MediaRules
{
    public const int MaxFiles = 200;

    public static string NotFound(Guid id) => $"File {id} was not found, or you may not see it.";

    public const string NoRight = "You may not change this file's description and keywords (Write extended attributes in Storage).";

    /// <summary>The concepts' names from Keywords; null and the unknown ids when some are not concepts.</summary>
    public static async Task<(IReadOnlyList<KeywordValues>? Keywords, IReadOnlyList<int> Unknown)> KeywordsAsync(
        IConceptDirectory concepts, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var wanted = ids.Where(i => i > 0).Distinct().ToList();
        if (wanted.Count == 0) return ([], []);
        var names = await concepts.NamesAsync(wanted, ct);
        var unknown = wanted.Where(id => names.All(n => n.Id != id)).ToList();
        if (unknown.Count > 0) return (null, unknown);
        return ([.. wanted.Select(id => names.First(n => n.Id == id)).Select(n => new KeywordValues(n.Id, n.NameAr, n.NameEn))], []);
    }

    public static ValidationError UnknownConcepts(IReadOnlyList<int> unknown) =>
        new("conceptIds", $"Not concepts of Keywords: {string.Join(", ", unknown)}. Choose keywords from Keywords (or create them there).");

    public static void Record(MediaItem item, IReadOnlyList<string> fields, string me, DateTimeOffset now, IMediaHistory history, IIntegrationEvents events)
    {
        history.Add(new MediaChange(item.Id, item.Version, fields, me, now));
        events.Publish(MediaEvents.ItemDescribed,
            new MediaItemDescribed(item.Id, item.Version, fields, [.. item.Keywords.Select(k => k.ConceptId)]), MediaEvents.FileSubject(item.Id));
    }
}

/// <summary>
/// The files with what Media knows about them, in the order asked: files the caller cannot see (in Storage) are left
/// out; files nobody described come back blank (version 0). Media's copy of each file's facts is refreshed on the way.
/// </summary>
public sealed record GetMediaQuery(IReadOnlyList<Guid> FileIds) : IQuery<Result<IReadOnlyList<MediaDto>>>;

public sealed class GetMediaHandler(IRepository<MediaItem> items, IStorageFiles storage, IAccessScopes access, TimeProvider clock, IOptions<MediaOptions> options,
    TakedownStates takedown)
    : IQueryHandler<GetMediaQuery, Result<IReadOnlyList<MediaDto>>>
{
    public async ValueTask<Result<IReadOnlyList<MediaDto>>> Handle(GetMediaQuery query, CancellationToken ct)
    {
        var ids = (query.FileIds ?? []).Distinct().ToList();
        if (ids.Count > MediaRules.MaxFiles) return Result<IReadOnlyList<MediaDto>>.Invalid(new ValidationError("fileIds", $"At most {MediaRules.MaxFiles} files at a time."));
        if (ids.Count == 0) return Result<IReadOnlyList<MediaDto>>.Success([]);

        var files = (await storage.GetAsync(ids, ct)).Where(f => f.CanRead).ToDictionary(f => f.Facts.Id);
        if (files.Count == 0) return Result<IReadOnlyList<MediaDto>>.Success([]);
        var known = (await items.ListAsync(new MediaByIdsSpec([.. files.Keys]), ct)).ToDictionary(i => i.Id);
        var rights = await RightsView.ForAsync(access, clock, options.Value, ct);

        var refreshed = false;
        var result = new List<MediaDto>(files.Count);
        foreach (var id in ids)
        {
            if (!files.TryGetValue(id, out var file)) continue;
            if (known.TryGetValue(id, out var item))
            {
                refreshed |= item.SyncFile(file.Facts);
                result.Add(MediaDto.From(item, file.CanEdit, rights).With(file));
            }
            else result.Add(MediaDto.Blank(file, rights));
        }
        if (refreshed) await items.SaveChangesAsync(ct);
        return Result<IReadOnlyList<MediaDto>>.Success(await takedown.ApplyAsync(result, rights, ct));
    }
}

/// <summary>
/// Save a file's texts (per language) and keywords (Keywords concept ids), replacing what was there.
/// <paramref name="Version"/> is the version the editor read (0 for a file nobody described yet).
/// </summary>
public sealed record DescribeMediaCommand(Guid FileId, int Version, IReadOnlyList<MediaTextValues> Texts, IReadOnlyList<int> ConceptIds)
    : ICommand<Result<MediaDto>>;

public sealed class DescribeMediaHandler(
    IRepository<MediaItem> items, IStorageFiles storage, IConceptDirectory concepts, IMediaHistory history,
    IIntegrationEvents events, IAccessScopes access, TimeProvider clock, IOptions<MediaOptions> options) : ICommandHandler<DescribeMediaCommand, Result<MediaDto>>
{
    public async ValueTask<Result<MediaDto>> Handle(DescribeMediaCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<MediaDto>.Unauthorized("Sign in first.");
        var file = (await storage.GetAsync([command.FileId], ct)).FirstOrDefault(f => f.IsFile && f.Facts.Id == command.FileId);
        if (file is null || !file.CanRead) return Result<MediaDto>.NotFound(MediaRules.NotFound(command.FileId));
        if (!file.CanEdit) return Result<MediaDto>.Forbidden(MediaRules.NoRight);

        var (keywords, unknown) = await MediaRules.KeywordsAsync(concepts, command.ConceptIds ?? [], ct);
        if (keywords is null) return Result<MediaDto>.Invalid(MediaRules.UnknownConcepts(unknown));

        var now = clock.GetUtcNow();
        var item = (await items.ListAsync(new MediaByIdsSpec([command.FileId]), ct)).FirstOrDefault();
        var current = item?.Version ?? 0;
        if (current != command.Version)
            return Result<MediaDto>.Conflict($"Someone changed this file's description meanwhile (version {current}, you read {command.Version}). Reload and try again.");

        var isNew = item is null;
        item ??= MediaItem.Create(file.Facts, me, now);
        item.SyncFile(file.Facts);
        var changes = item.Describe(command.Texts ?? [], keywords, me, now);
        var rights = await RightsView.ForAsync(access, clock, options.Value, ct);
        if (changes.Count == 0) return MediaDto.From(item, true, rights).With(file);

        MediaRules.Record(item, changes, me, now, history, events);
        if (isNew) await items.AddAsync(item, ct);
        else await items.UpdateAsync(item, ct);
        return MediaDto.From(item, true, rights).With(file);
    }
}

/// <summary>
/// Bulk tagging: add and remove keywords on several files, keeping their other keywords and their texts. Files the
/// caller may not change are skipped (and listed with the reason); the others change together.
/// </summary>
public sealed record ChangeKeywordsCommand(IReadOnlyList<Guid> FileIds, IReadOnlyList<int> Add, IReadOnlyList<int> Remove)
    : ICommand<Result<BulkResult>>;

public sealed class ChangeKeywordsHandler(
    IRepository<MediaItem> items, IStorageFiles storage, IConceptDirectory concepts, IMediaHistory history,
    IIntegrationEvents events, IAccessScopes access, TimeProvider clock) : ICommandHandler<ChangeKeywordsCommand, Result<BulkResult>>
{
    public async ValueTask<Result<BulkResult>> Handle(ChangeKeywordsCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<BulkResult>.Unauthorized("Sign in first.");
        var ids = (command.FileIds ?? []).Distinct().ToList();
        if (ids.Count == 0 || ids.Count > MediaRules.MaxFiles)
            return Result<BulkResult>.Invalid(new ValidationError("fileIds", $"Choose 1 to {MediaRules.MaxFiles} files."));
        var remove = (command.Remove ?? []).Distinct().ToList();
        if ((command.Add ?? []).Count == 0 && remove.Count == 0)
            return Result<BulkResult>.Invalid(new ValidationError("add", "Choose keywords to add or remove."));

        var (add, unknown) = await MediaRules.KeywordsAsync(concepts, command.Add ?? [], ct);
        if (add is null) return Result<BulkResult>.Invalid(MediaRules.UnknownConcepts(unknown));

        var files = (await storage.GetAsync(ids, ct)).Where(f => f.IsFile).ToDictionary(f => f.Facts.Id);
        var known = (await items.ListAsync(new MediaByIdsSpec([.. files.Keys]), ct)).ToDictionary(i => i.Id);
        var now = clock.GetUtcNow();
        var changed = new List<Guid>();
        var skipped = new List<BulkSkip>();
        var created = new List<MediaItem>();
        foreach (var id in ids)
        {
            if (!files.TryGetValue(id, out var file) || !file.CanRead) { skipped.Add(new(id, MediaRules.NotFound(id))); continue; }
            if (!file.CanEdit) { skipped.Add(new(id, MediaRules.NoRight)); continue; }
            var isNew = !known.TryGetValue(id, out var item);
            item ??= MediaItem.Create(file.Facts, me, now);
            item.SyncFile(file.Facts);
            IReadOnlyList<string> changes;
            try { changes = item.ChangeKeywords(add, remove, me, now); }
            catch (DomainException e) { skipped.Add(new(id, e.Message)); continue; }
            if (changes.Count == 0) continue;
            MediaRules.Record(item, changes, me, now, history, events);
            if (isNew) created.Add(item);
            changed.Add(id);
        }
        if (created.Count > 0) await items.AddRangeAsync(created, ct); // saves the changed ones and the history too
        else if (changed.Count > 0) await items.SaveChangesAsync(ct);
        return new BulkResult(changed, skipped);
    }
}

/// <summary>A file's history (who changed what, when), newest first.</summary>
public sealed record MediaHistoryQuery(Guid FileId, int Take = 50) : IQuery<Result<IReadOnlyList<MediaChangeDto>>>;

public sealed class MediaHistoryHandler(IReadRepository<MediaChange> changes, IStorageFiles storage)
    : IQueryHandler<MediaHistoryQuery, Result<IReadOnlyList<MediaChangeDto>>>
{
    public async ValueTask<Result<IReadOnlyList<MediaChangeDto>>> Handle(MediaHistoryQuery query, CancellationToken ct)
    {
        var file = (await storage.GetAsync([query.FileId], ct)).FirstOrDefault(f => f.Facts.Id == query.FileId);
        if (file is null || !file.CanRead) return Result<IReadOnlyList<MediaChangeDto>>.NotFound(MediaRules.NotFound(query.FileId));
        var rows = await changes.ListAsync(new MediaHistorySpec(query.FileId, Math.Clamp(query.Take, 1, 200)), ct);
        return rows.Select(c => new MediaChangeDto(c.Version, c.Fields.Split(' ', StringSplitOptions.RemoveEmptyEntries), c.ChangedBy, c.ChangedAt)).ToList();
    }
}

/// <summary>
/// Search the files the caller can see by their texts and keywords. <paramref name="Q"/> matches every word in the
/// descriptions, alt text, captions, credits, keyword names and file name (Arabic letter forms and diacritics
/// ignored), or a Keywords concept it names (any label or synonym, so "Cairo" finds files tagged القاهرة).
/// <paramref name="ConceptIds"/> must all be keywords of the file. <paramref name="UploadedBy"/>: a user id, or
/// <c>me</c> for the caller. <paramref name="PublicOnly"/>: only files in public folders (for published pages).
/// <paramref name="Rights"/>: files whose rights are in that state now (<c>Expiring</c>: ending within
/// <paramref name="ExpiringDays"/>, default the <c>RightsWarningDays</c> setting); <paramref name="Licences"/>: files
/// under any of these licences. <paramref name="Withdrawn"/>: true, only files withdrawn (whole, or a version); false,
/// leave out what is withdrawn now (what pickers ask); null, both. Newest uploads first; expiring files soonest first, expired ones latest ended first.
/// </summary>
public sealed record SearchMediaQuery(
    string? Q = null,
    IReadOnlyList<int>? ConceptIds = null,
    IReadOnlyList<MediaKind>? Kinds = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? UploadedBy = null,
    Guid? FolderId = null,
    int Skip = 0,
    int Take = 20,
    bool PublicOnly = false,
    RightsState? Rights = null,
    IReadOnlyList<RightsLicence>? Licences = null,
    int? ExpiringDays = null,
    bool? Withdrawn = null) : IQuery<Result<MediaPage>>
{
    /// <summary>The <see cref="UploadedBy"/> that means the caller.</summary>
    public const string Me = "me";
}

public sealed class SearchMediaHandler(IReadRepository<MediaItem> items, IStorageFiles storage, IConceptDirectory concepts, IOptions<MediaOptions> options,
    IAccessScopes access, TimeProvider clock, TakedownStates takedown)
    : IQueryHandler<SearchMediaQuery, Result<MediaPage>>
{
    /// <summary>Candidates read per round; the rounds stop after <see cref="MaxRounds"/> (a page may then be short, HasMore true).</summary>
    public const int Batch = 100;
    public const int MaxRounds = 10;

    public async ValueTask<Result<MediaPage>> Handle(SearchMediaQuery query, CancellationToken ct)
    {
        var take = query.Take;
        if (take < 1 || take > options.Value.MaxPageSize || query.Skip < 0)
            return Result<MediaPage>.Invalid(new ValidationError("take", $"Ask for 1 to {options.Value.MaxPageSize} results from a skip of 0 or more."));

        var uploadedBy = string.IsNullOrWhiteSpace(query.UploadedBy) ? null : query.UploadedBy.Trim();
        if (string.Equals(uploadedBy, SearchMediaQuery.Me, StringComparison.OrdinalIgnoreCase))
        {
            if (access.UserId is not { Length: > 0 } me) return Result<MediaPage>.Unauthorized("Sign in first.");
            uploadedBy = me;
        }

        if (query.ExpiringDays is < 0 or > 3650)
            return Result<MediaPage>.Invalid(new ValidationError("expiringDays", "Ask for 0 to 3650 days."));
        if (query.Rights is { } asked && !Enum.IsDefined(asked))
            return Result<MediaPage>.Invalid(new ValidationError("rights", "Unknown rights state."));

        var view = await RightsView.ForAsync(access, clock, options.Value, ct);
        if (query.ExpiringDays is { } days) view = view with { Warning = TimeSpan.FromDays(days) };
        var licences = (query.Licences ?? []).Distinct().ToList();
        var rightsFilter = query.Rights is null && licences.Count == 0 ? null
            : new RightsFilter(query.Rights, licences, view.Now, view.Now + view.Warning);

        var words = SearchText.Words(query.Q);
        var expanded = words.Count > 0 ? await concepts.MatchAsync(query.Q!.Trim(), options.Value.MaxExpandedConcepts, ct) : [];
        var filter = new MediaFilter(words, [.. (query.ConceptIds ?? []).Distinct()], expanded, [.. (query.Kinds ?? []).Distinct()],
            query.From, query.To, uploadedBy, query.FolderId, rightsFilter);

        // Withdrawn files: only those, or without them. A withdrawn version hides its file only while it is the current one.
        var versionGone = new HashSet<Guid>();
        if (query.Withdrawn is true)
        {
            var only = await takedown.WithdrawnIdsAsync(wholeFileOnly: false, ct);
            if (only.Count == 0) return new MediaPage([], query.Skip, take, false);
            filter = filter with { OnlyIds = only };
        }
        else if (query.Withdrawn is false)
        {
            var whole = await takedown.WithdrawnIdsAsync(wholeFileOnly: true, ct);
            filter = filter with { ExceptIds = whole };
            versionGone = [.. (await takedown.WithdrawnIdsAsync(wholeFileOnly: false, ct)).Except(whole)];
        }

        var visible = new List<MediaDto>();
        var toSkip = query.Skip;
        var offset = 0;
        var more = false;
        for (var round = 0; round < MaxRounds; round++)
        {
            var batch = await items.ListAsync(new MediaSearchSpec(filter, offset, Batch), ct);
            offset += batch.Count;
            if (batch.Count == 0) break;
            var files = (await storage.GetAsync([.. batch.Select(b => b.Id)], ct)).Where(f => f.CanRead).ToDictionary(f => f.Facts.Id);
            // The files of this round whose current version is the withdrawn one.
            var hidden = new HashSet<Guid>();
            var suspects = batch.Where(b => versionGone.Contains(b.Id) && files.ContainsKey(b.Id))
                .Select(b => MediaDto.From(b, false, view).With(files[b.Id])).ToList();
            if (suspects.Count > 0)
                hidden = [.. (await takedown.ApplyAsync(suspects, view, ct)).Where(f => f.Takedown.CurrentVersionWithdrawn).Select(f => f.FileId)];
            foreach (var item in batch)
            {
                if (!files.TryGetValue(item.Id, out var file) || hidden.Contains(item.Id)) continue;
                if (query.PublicOnly && file.PublicPath is null) continue;
                if (toSkip > 0) { toSkip--; continue; }
                if (visible.Count == take) { more = true; break; }
                visible.Add(MediaDto.From(item, file.CanEdit, view).With(file));
            }
            if (more || batch.Count < Batch) break;
            if (round == MaxRounds - 1) more = true; // stopped early: there may be more
        }
        return new MediaPage(await takedown.ApplyAsync(visible, view, ct), query.Skip, take, more);
    }
}

/// <summary>
/// Record or change a file's rights (licence, holder, source, credit requirement, usage restrictions, validity),
/// replacing what was there. Needs <c>media.rights</c> and a file the caller can see in Storage (Write extended
/// attributes are not needed: rights are Media's, not the file's). <paramref name="Version"/> is the version the
/// editor read (0 for a file nobody described yet). Leaves a history row and publishes <c>media.rights-changed.v1</c>.
/// </summary>
public sealed record SetRightsCommand(Guid FileId, int Version, MediaRightsValues Rights) : ICommand<Result<MediaDto>>;

public sealed class SetRightsHandler(
    IRepository<MediaItem> items, IStorageFiles storage, IMediaHistory history, IIntegrationEvents events, IAccessScopes access,
    TimeProvider clock, IOptions<MediaOptions> options, RightsReminders reminders) : ICommandHandler<SetRightsCommand, Result<MediaDto>>
{
    public const string NoRight = "You may not change files' rights (media.rights).";

    public async ValueTask<Result<MediaDto>> Handle(SetRightsCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<MediaDto>.Unauthorized("Sign in first.");
        var view = await RightsView.ForAsync(access, clock, options.Value, ct);
        if (!view.CanManage) return Result<MediaDto>.Forbidden(NoRight);
        var file = (await storage.GetAsync([command.FileId], ct)).FirstOrDefault(f => f.IsFile && f.Facts.Id == command.FileId);
        if (file is null || !file.CanRead) return Result<MediaDto>.NotFound(MediaRules.NotFound(command.FileId));

        var item = (await items.ListAsync(new MediaByIdsSpec([command.FileId]), ct)).FirstOrDefault();
        var current = item?.Version ?? 0;
        if (current != command.Version)
            return Result<MediaDto>.Conflict($"Someone changed this file meanwhile (version {current}, you read {command.Version}). Reload and try again.");

        var now = view.Now;
        var isNew = item is null;
        item ??= MediaItem.Create(file.Facts, me, now);
        item.SyncFile(file.Facts);
        var before = item.RightsExpireAt;
        var changes = item.SetRights(command.Rights, me, now);
        if (changes.Count == 0) return MediaDto.From(item, file.CanEdit, view).With(file);

        history.Add(new MediaChange(item.Id, item.Version, changes, me, now));
        events.Publish(MediaEvents.RightsChanged,
            new MediaRightsChanged(item.Id, item.Version, changes, item.Licence.ToString(), item.RightsValidFrom, item.RightsExpireAt, before),
            MediaEvents.FileSubject(item.Id));
        // A new end: the reminders about the old one are done (the expiry job raises new ones).
        if (before != item.RightsExpireAt) await reminders.CloseAsync(item.Id, null, ct);
        if (isNew) await items.AddAsync(item, ct);
        else await items.UpdateAsync(item, ct);
        return MediaDto.From(item, file.CanEdit, view).With(file);
    }
}

/// <summary>
/// The files whose rights end before <paramref name="Before"/> (default: now + the warning period) and after
/// <paramref name="After"/> (default: none, so expired ones are included), soonest first, that the caller can see.
/// For people with <c>media.rights</c>.
/// </summary>
public sealed record RightsDueQuery(DateTimeOffset? Before = null, DateTimeOffset? After = null, int Skip = 0, int Take = 50)
    : IQuery<Result<IReadOnlyList<RightsDueDto>>>;

public sealed class RightsDueHandler(IReadRepository<MediaItem> items, IStorageFiles storage, IAccessScopes access, TimeProvider clock,
    IOptions<MediaOptions> options) : IQueryHandler<RightsDueQuery, Result<IReadOnlyList<RightsDueDto>>>
{
    public async ValueTask<Result<IReadOnlyList<RightsDueDto>>> Handle(RightsDueQuery query, CancellationToken ct)
    {
        if (query.Take < 1 || query.Take > options.Value.MaxPageSize || query.Skip < 0)
            return Result<IReadOnlyList<RightsDueDto>>.Invalid(new ValidationError("take", $"Ask for 1 to {options.Value.MaxPageSize} results from a skip of 0 or more."));
        var view = await RightsView.ForAsync(access, clock, options.Value, ct);
        if (!view.CanManage) return Result<IReadOnlyList<RightsDueDto>>.Forbidden(SetRightsHandler.NoRight);

        var before = query.Before ?? view.Now + view.Warning;
        var rows = await items.ListAsync(new RightsDueSpec(before, query.After, query.Skip, query.Take), ct);
        if (rows.Count == 0) return Result<IReadOnlyList<RightsDueDto>>.Success([]);
        var visible = (await storage.GetAsync([.. rows.Select(r => r.Id)], ct)).Where(f => f.CanRead).Select(f => f.Facts.Id).ToHashSet();
        return rows.Where(r => visible.Contains(r.Id))
            .Select(r => new RightsDueDto(r.Id, r.FileName, r.Kind, r.Licence, r.RightsHolder, r.RightsExpireAt!.Value,
                MediaRights.StateAt(r, view.Now, view.Warning), r.Version))
            .ToList();
    }
}

/// <summary>
/// Storage's events: a file in the recycle bin (or purged) leaves search; a restored one comes back. Only items Media
/// already has are touched. Saved by the platform with the inbox row.
/// </summary>
public sealed class StorageEventsHandler(IRepository<MediaItem> items, RightsReminders reminders) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Type is not (MediaEvents.StorageDeleted or MediaEvents.StoragePurged or MediaEvents.StorageRestored)) return;
        var data = envelope.DataAs<StorageItemChanged>();
        if (data is null || !string.Equals(data.Kind, "File", StringComparison.OrdinalIgnoreCase)) return;
        var item = await items.GetByIdAsync(data.ItemId, ct);
        if (item is null) return;
        if (envelope.Type != MediaEvents.StorageRestored) await reminders.CloseAsync(data.ItemId, null, ct);
        if (envelope.Type == MediaEvents.StorageRestored) item.MarkFileRestored();
        else item.MarkFileDeleted();
    }
}
