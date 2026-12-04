using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.Media.Infrastructure.Data;

namespace soft.square.net.WebApi.Modules.Media.Web.Lookups;

/// <summary>
/// <c>media.file-details</c>: Storage's details-pane convention (a lookup named <c>file-details</c>, key = the Storage
/// file id, <c>extra.rows</c> = <c>[{ label, value }]</c> in the request's language). The Files explorer resolves the
/// ids of the files it lists. Rows are what Media stored when the file was last described (labels in Arabic and in
/// English); search runs on the description.
/// <para>Like Storage's own routes, it needs the module's door permission; an id only resolves when the caller already
/// knows it (the explorer lists only files the caller can see, and file ids are random).</para>
/// </summary>
public sealed class MediaLookups : ILookupModule
{
    public const string FileDetails = "file-details";

    public void Register(ILookupBuilder lookups) =>
        lookups.For<FileDetailsRow>(FileDetails)
            .Label("Media file details", "A file's description and keywords, as rows for the Files explorer's details pane.")
            .Permission(MediaPermissions.Access)
            .Source(FileDetailsRow.Query)
            .Key(r => r.Id)
            .Text(r => r.Name)
            .SearchOn(nameof(FileDetailsRow.Name))
            .OrderBy(r => r.Name)
            .Columns(nameof(FileDetailsRow.Rows));
}

/// <summary>One row of <c>media.file-details</c>: a described file and its details-pane rows in the request's language.</summary>
public sealed class FileDetailsRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Rows { get; set; } = "[]";

    public static IQueryable<FileDetailsRow> Query(IServiceProvider services)
    {
        var db = services.GetRequiredService<MediaDbContext>();
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar"
            ? db.Items.Where(i => !i.FileDeleted).Select(i => new FileDetailsRow { Id = i.Id, Name = i.FileName, Rows = i.DetailsAr })
            : db.Items.Where(i => !i.FileDeleted).Select(i => new FileDetailsRow { Id = i.Id, Name = i.FileName, Rows = i.DetailsEn });
    }
}
