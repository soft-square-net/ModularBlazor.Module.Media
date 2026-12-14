using System.Globalization;
using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Module.Media.Dialogs;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Search;

public partial class MediaSearch
{
    public const int PageSize = 24;

    /// <summary>The "Expiring" filter's period, sent with it so the label always says what it searches.</summary>
    public const int ExpiringDays = 30;

    private static readonly MediaKind[] Kinds = [MediaKind.Image, MediaKind.Video, MediaKind.Audio, MediaKind.Document, MediaKind.Other];

    /// <summary>The open folder, when there is one: offers "In this folder only".</summary>
    [Parameter] public Guid? FolderId { get; set; }

    /// <summary>Only files in public folders (the picker for published content).</summary>
    [Parameter] public bool PublicOnly { get; set; }

    /// <summary>Leave withdrawn files out (the picker) instead of offering them as a filter.</summary>
    [Parameter] public bool HideWithdrawn { get; set; }

    /// <summary>The kinds to start with (the picker narrows to images when it accepts images only).</summary>
    [Parameter] public IReadOnlyList<MediaKind>? InitialKinds { get; set; }

    /// <summary>Why a result cannot be chosen, or null.</summary>
    [Parameter] public Func<MediaDto, string?>? Refuse { get; set; }

    /// <summary>The chosen files (Pick mode), marked in the grid.</summary>
    [Parameter] public IReadOnlySet<Guid>? Chosen { get; set; }

    [Parameter] public EventCallback<MediaDto> OnChoose { get; set; }

    /// <summary>Words to offer as quick searches (a post's own keywords).</summary>
    [Parameter] public IReadOnlyList<string>? Suggestions { get; set; }

    private string _q = "";
    private readonly HashSet<MediaKind> _kinds = [];
    private readonly List<ChosenConcept> _concepts = [];
    private DateTime? _from;
    private DateTime? _to;
    private bool _mine;
    private bool _inFolder;
    private string _rights = "";
    private string _licence = "";
    private bool _withdrawnOnly;
    private readonly List<MediaDto> _results = [];
    private bool _hasMore;
    private bool _searched;

    private bool HasFilters => _kinds.Count > 0 || _concepts.Count > 0 || _from is not null || _to is not null || _mine || _inFolder
                               || _rights.Length > 0 || _licence.Length > 0 || _withdrawnOnly;

    private static bool Arabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "en";

    protected override async Task OnInitializedAsync()
    {
        foreach (var kind in InitialKinds ?? []) _kinds.Add(kind);
        await SearchAsync();
    }

    /// <summary>Runs the search again (after a file was described).</summary>
    public Task RefreshAsync() => InvokeAsync(SearchAsync);

    private async Task SearchAsync()
    {
        _results.Clear();
        _hasMore = false;
        await LoadAsync(0);
    }

    private Task MoreAsync() => LoadAsync(_results.Count);

    private async Task LoadAsync(int skip)
    {
        MediaPage? page = null;
        await RunAsync(async () => page = await Api.SearchAsync(
            q: string.IsNullOrWhiteSpace(_q) ? null : _q.Trim(),
            conceptIds: _concepts.Count == 0 ? null : _concepts.Select(c => c.Id),
            kinds: _kinds.Count == 0 ? null : _kinds,
            from: _from is { } from ? new DateTimeOffset(from.Date, TimeZoneInfo.Local.GetUtcOffset(from.Date)) : null,
            to: _to is { } to ? new DateTimeOffset(to.Date.AddDays(1), TimeZoneInfo.Local.GetUtcOffset(to.Date)) : null,
            uploadedBy: _mine ? "me" : null,
            folderId: _inFolder ? FolderId : null,
            skip: skip,
            take: PageSize,
            publicOnly: PublicOnly ? true : null,
            rights: Enum.TryParse<RightsState>(_rights, out var state) ? state : null,
            licences: Enum.TryParse<RightsLicence>(_licence, out var licence) ? [licence] : null,
            expiringDays: _rights == nameof(RightsState.Expiring) ? ExpiringDays : null,
            withdrawn: HideWithdrawn ? false : _withdrawnOnly ? true : null), toast: false);
        _searched = true;
        if (page is null) return;
        _results.AddRange(page.Items.Where(i => _results.All(r => r.FileId != i.FileId)));
        _hasMore = page.HasMore;
    }

    private async Task SuggestAsync(string words)
    {
        _q = words;
        await SearchAsync();
    }

    private async Task ToggleKindAsync(MediaKind kind)
    {
        if (!_kinds.Remove(kind)) _kinds.Add(kind);
        await SearchAsync();
    }

    private async Task RemoveConceptAsync(ChosenConcept concept)
    {
        _concepts.Remove(concept);
        await SearchAsync();
    }

    private async Task ClearAsync()
    {
        _kinds.Clear();
        _concepts.Clear();
        (_from, _to, _mine, _inFolder, _rights, _licence, _withdrawnOnly) = (null, null, false, false, "", "", false);
        await SearchAsync();
    }

    /// <summary>Keywords' picker: files must have every chosen keyword.</summary>
    private async Task ChooseConceptsAsync()
    {
        DialogResult result;
        try
        {
            result = await Dialogs.ShowAsync(MediaDialogs.PickConcepts, new
            {
                multiple = true,
                selected = _concepts.Select(c => c.Id.ToString(CultureInfo.InvariantCulture)).ToArray(),
                language = Arabic ? "ar" : "en",
            });
        }
        catch (ModuleDialogException ex)
        {
            Error = L["Keywords are chosen from the Keywords module, which is not available: {0}", ex.Message];
            return;
        }
        if (result.Canceled || result.As<PickedConcepts>() is not { } picked) return;
        _concepts.Clear();
        foreach (var c in picked.Concepts ?? [])
            if (int.TryParse(c.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) _concepts.Add(new ChosenConcept(id, c.Name));
        await SearchAsync();
    }

    private string KindText(MediaKind kind) => kind switch
    {
        MediaKind.Image => L["Images"],
        MediaKind.Video => L["Videos"],
        MediaKind.Audio => L["Audio"],
        MediaKind.Document => L["Documents"],
        _ => L["Other files"],
    };

    /// <summary>The file's type as its name says it ("PDF", "DOCX"), else the name of its kind.</summary>
    private string TypeText(MediaDto file) => System.IO.Path.GetExtension(file.FileName) is { Length: > 1 and <= 6 } extension
        ? extension[1..].ToUpperInvariant() : KindText(file.Kind);

    /// <summary>The rights filter's options ("Expiring in 30 days" names the server's default warning period).</summary>
    private string StateFilterText(RightsState state) => state switch
    {
        RightsState.Expiring => L["Expiring within 30 days"],
        RightsState.Expired => L["Expired"],
        RightsState.NotYetValid => L["Not yet valid"],
        RightsState.Unknown => L["Not recorded"],
        _ => L["Valid"],
    };

    private static MediaTextDto? TextOf(MediaDto file)
    {
        var first = Arabic ? "ar" : "en";
        return file.Texts.FirstOrDefault(t => t.Language == first) ?? file.Texts.FirstOrDefault();
    }

    private static string? DescriptionOf(MediaDto file) => TextOf(file) is { } t
        ? new[] { t.Description, t.Caption }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) : null;

    private static string AltOf(MediaDto file) => TextOf(file)?.AltText ?? "";

    private static string NameOf(MediaKeywordDto k) => (Arabic ? k.NameAr ?? k.NameEn : k.NameEn ?? k.NameAr) ?? $"#{k.ConceptId}";

    private sealed record ChosenConcept(int Id, string Name);

    private sealed record PickedConcepts(List<PickedConcept>? Concepts);

    private sealed record PickedConcept(string Id, string Name);
}
