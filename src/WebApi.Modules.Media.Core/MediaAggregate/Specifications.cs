using System.Linq.Expressions;

namespace soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

/// <summary>Media items by file id, with their texts and keywords.</summary>
public sealed class MediaByIdsSpec : Specification<MediaItem>
{
    public MediaByIdsSpec(IReadOnlyCollection<Guid> ids) =>
        Query.Where(m => ids.Contains(m.Id)).Include(m => m.Texts).Include(m => m.Keywords);
}

/// <summary>A media item's history, newest first.</summary>
public sealed class MediaHistorySpec : Specification<MediaChange>
{
    public MediaHistorySpec(Guid fileId, int take) =>
        Query.Where(c => c.FileId == fileId).OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).Take(take);
}

/// <summary>What a search asks for; every part is optional and they all apply (AND).</summary>
public sealed record MediaFilter(
    IReadOnlyList<string> Words,
    IReadOnlyList<int> ConceptIds,
    IReadOnlyList<int> ExpandedConceptIds,
    IReadOnlyList<MediaKind> Kinds,
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? UploadedBy,
    Guid? FolderId,
    RightsFilter? Rights = null)
{
    /// <summary>Only these files (the withdrawn ones).</summary>
    public IReadOnlyList<Guid>? OnlyIds { get; init; }
    /// <summary>Not these files.</summary>
    public IReadOnlyList<Guid>? ExceptIds { get; init; }
}

/// <summary>
/// The rights part of a search: one state at <see cref="Now"/> (the same rules as <see cref="MediaRights.StateAt(RightsLicence, DateTimeOffset?, DateTimeOffset?, DateTimeOffset, TimeSpan)"/>,
/// with <see cref="ExpiringBefore"/> = now + the warning period) and/or licences (any of them).
/// </summary>
public sealed record RightsFilter(RightsState? State, IReadOnlyList<RightsLicence> Licences, DateTimeOffset Now, DateTimeOffset ExpiringBefore);

/// <summary>
/// The candidates of a search, newest upload first: not deleted; every word in the search key, or (with
/// <see cref="MediaFilter.ExpandedConceptIds"/>) about a concept the query names; about every concept asked for; of
/// one of the kinds; uploaded in the range, by the person, in the folder. Access is checked afterwards with Storage.
/// </summary>
public sealed class MediaSearchSpec : Specification<MediaItem>
{
    public MediaSearchSpec(MediaFilter filter, int skip, int take)
    {
        Query.Where(m => !m.FileDeleted);
        if (filter.Words.Count > 0)
        {
            // The words match the texts, or the query names a concept (any of its labels or synonyms) the file is about.
            Expression<Func<MediaItem, bool>> words = m => true;
            foreach (var word in filter.Words)
            {
                var w = word;
                words = And(words, m => m.SearchKey.Contains(w));
            }
            var expanded = filter.ExpandedConceptIds.ToList();
            Query.Where(expanded.Count == 0 ? words : Or(words, m => m.Keywords.Any(k => expanded.Contains(k.ConceptId))));
        }
        foreach (var concept in filter.ConceptIds)
            Query.Where(m => m.Keywords.Any(k => k.ConceptId == concept));
        if (filter.Kinds.Count > 0) Query.Where(m => filter.Kinds.Contains(m.Kind));
        if (filter.From is { } from) Query.Where(m => m.UploadedAt >= from);
        if (filter.To is { } to) Query.Where(m => m.UploadedAt < to);
        if (!string.IsNullOrEmpty(filter.UploadedBy)) Query.Where(m => m.UploadedBy == filter.UploadedBy);
        if (filter.FolderId is { } folder) Query.Where(m => m.FolderId == folder);
        if (filter.OnlyIds is { } only) Query.Where(m => only.Contains(m.Id));
        if (filter.ExceptIds is { Count: > 0 } except) Query.Where(m => !except.Contains(m.Id));
        if (filter.Rights is { } rights)
        {
            if (rights.Licences.Count > 0) Query.Where(m => rights.Licences.Contains(m.Licence));
            if (rights.State is { } state) Query.Where(StateIs(state, rights.Now, rights.ExpiringBefore));
        }
        // Expiring and expired files come soonest (or most recently) ended first: the order people act on them in.
        if (filter.Rights?.State is RightsState.Expiring) Query.OrderBy(m => m.RightsExpireAt).ThenBy(m => m.Id);
        else if (filter.Rights?.State is RightsState.Expired) Query.OrderByDescending(m => m.RightsExpireAt).ThenBy(m => m.Id);
        else Query.OrderByDescending(m => m.UploadedAt).ThenBy(m => m.Id);
        Query.Skip(skip).Take(take).Include(m => m.Texts).Include(m => m.Keywords);
    }

    /// <summary>The items in a rights state at <paramref name="now"/>, in SQL (null dates written out, so every engine agrees).</summary>
    public static Expression<Func<MediaItem, bool>> StateIs(RightsState state, DateTimeOffset now, DateTimeOffset expiringBefore) => state switch
    {
        RightsState.Expired => m => m.RightsExpireAt != null && m.RightsExpireAt <= now,
        RightsState.NotYetValid => m => (m.RightsExpireAt == null || m.RightsExpireAt > now) && m.RightsValidFrom != null && m.RightsValidFrom > now,
        RightsState.Expiring => m => (m.RightsValidFrom == null || m.RightsValidFrom <= now)
                                     && m.RightsExpireAt != null && m.RightsExpireAt > now && m.RightsExpireAt <= expiringBefore,
        RightsState.Unknown => m => (m.RightsValidFrom == null || m.RightsValidFrom <= now)
                                    && (m.RightsExpireAt == null || m.RightsExpireAt > expiringBefore) && m.Licence == RightsLicence.Unknown,
        _ => m => (m.RightsValidFrom == null || m.RightsValidFrom <= now)
                  && (m.RightsExpireAt == null || m.RightsExpireAt > expiringBefore) && m.Licence != RightsLicence.Unknown,
    };

    private static Expression<Func<MediaItem, bool>> And(Expression<Func<MediaItem, bool>> a, Expression<Func<MediaItem, bool>> b) =>
        Combine(a, b, Expression.AndAlso);

    private static Expression<Func<MediaItem, bool>> Or(Expression<Func<MediaItem, bool>> a, Expression<Func<MediaItem, bool>> b) =>
        Combine(a, b, Expression.OrElse);

    private static Expression<Func<MediaItem, bool>> Combine(Expression<Func<MediaItem, bool>> a, Expression<Func<MediaItem, bool>> b,
        Func<Expression, Expression, BinaryExpression> join)
    {
        var p = a.Parameters[0];
        var right = new Rebind(b.Parameters[0], p).Visit(b.Body);
        return Expression.Lambda<Func<MediaItem, bool>>(join(a.Body, right), p);
    }

    private sealed class Rebind(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}

/// <summary>
/// The items whose rights end in (<paramref name="after"/>, <paramref name="before"/>], soonest first, files in the
/// recycle bin left out: what a scheduler warns about (MD3), and the "rights due" list. No access check: callers that
/// answer a person filter the result through Storage.
/// </summary>
public sealed class RightsDueSpec : Specification<MediaItem>
{
    public RightsDueSpec(DateTimeOffset before, DateTimeOffset? after, int skip, int take)
    {
        Query.Where(m => !m.FileDeleted && m.RightsExpireAt != null && m.RightsExpireAt <= before);
        if (after is { } from) Query.Where(m => m.RightsExpireAt > from);
        Query.OrderBy(m => m.RightsExpireAt).ThenBy(m => m.Id).Skip(skip).Take(take);
    }
}
