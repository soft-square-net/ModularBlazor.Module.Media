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
    Guid? FolderId);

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
        Query.OrderByDescending(m => m.UploadedAt).ThenBy(m => m.Id).Skip(skip).Take(take)
            .Include(m => m.Texts).Include(m => m.Keywords);
    }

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
