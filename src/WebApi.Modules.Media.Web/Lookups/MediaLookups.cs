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
/// <para><c>media.credits</c> and <c>media.rights-holders</c>: the distinct credit texts (any language) and rights
/// holders already given to files, each with how many files use it (<c>extra.uses</c>), so the describe and rights
/// forms can offer what was typed before and credits stay consistent. Key and text are the value itself (it is what
/// the file stores). Deleted files are left out. The lookup contract has no "allow a new value": a form that also takes
/// a new credit keeps its own text input next to the picker.</para>
/// </summary>
public sealed class MediaLookups : ILookupModule
{
    public const string FileDetails = "file-details";
    public const string Credits = "credits";
    public const string RightsHolders = "rights-holders";

    public void Register(ILookupBuilder lookups)
    {
        lookups.For<FileDetailsRow>(FileDetails)
            .Label("Media file details", "A file's description and keywords, as rows for the Files explorer's details pane.")
            .Permission(MediaPermissions.Access)
            .Source(FileDetailsRow.Query)
            .Key(r => r.Id)
            .Text(r => r.Name)
            .SearchOn(nameof(FileDetailsRow.Name))
            .OrderBy(r => r.Name)
            .Columns(nameof(FileDetailsRow.Rows));

        lookups.For<UsedTextRow>(Credits)
            .Label("Media credits", "The credits already given to files, with how many files use each.")
            .Permission(MediaPermissions.Access)
            .Source(UsedTextRow.Credits)
            .Key(r => r.Text)
            .Text(r => r.Text)
            .SearchOn(nameof(UsedTextRow.Text))
            .OrderBy(r => r.Text)
            .Columns(nameof(UsedTextRow.Uses));

        lookups.For<UsedTextRow>(RightsHolders)
            .Label("Media rights holders", "The rights holders already given to files, with how many files use each.")
            .Permission(MediaPermissions.Access)
            .Source(UsedTextRow.RightsHolders)
            .Key(r => r.Text)
            .Text(r => r.Text)
            .SearchOn(nameof(UsedTextRow.Text))
            .OrderBy(r => r.Text)
            .Columns(nameof(UsedTextRow.Uses));
    }
}

/// <summary>
/// One row of <c>media.credits</c> or <c>media.rights-holders</c>: a text files already use and the number of files
/// using it. A file that gives the same credit in two languages counts once.
/// </summary>
public sealed class UsedTextRow
{
    public string Text { get; set; } = "";
    public int Uses { get; set; }

    public static IQueryable<UsedTextRow> Credits(IServiceProvider services) =>
        services.GetRequiredService<MediaDbContext>().Items
            .Where(i => !i.FileDeleted)
            // The result-selector form is a plain join (no APPLY, which SQLite and older MySQL lack).
            .SelectMany(i => i.Texts, (i, t) => new { i.Id, Text = t.Credit! })
            .Where(x => x.Text != null && x.Text != "")
            .Distinct()
            .GroupBy(x => x.Text)
            .Select(g => new UsedTextRow { Text = g.Key, Uses = g.Count() });

    public static IQueryable<UsedTextRow> RightsHolders(IServiceProvider services) =>
        services.GetRequiredService<MediaDbContext>().Items
            .Where(i => !i.FileDeleted && i.RightsHolder != null && i.RightsHolder != "")
            .GroupBy(i => i.RightsHolder!)
            .Select(g => new UsedTextRow { Text = g.Key, Uses = g.Count() });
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
