using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data;

/// <summary>Adds history rows to the request's DbContext; the change's save writes them.</summary>
public sealed class MediaHistory(MediaDbContext db) : IMediaHistory
{
    public void Add(MediaChange change) => db.Changes.Add(change);
}
