using System.Text.Json;
using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.WebApi.Modules.Media.Client;

using soft.square.net.Module.Media.Takedown;

namespace soft.square.net.Module.Media.Dialogs;

public partial class DescribeDialog
{
    [CascadingParameter] public IDialogReference Dialog { get; set; } = default!;

    /// <summary>
    /// The caller's parameters (web JSON): Storage's explorer sends ids and folderId; a post editor may send the post's
    /// keyword names (suggestions) and its id (postId: context for "Suggest with AI").
    /// </summary>
    // { ids, folderId?, suggestions?, postId? } (Storage's older "storage:file-action"), or the platform's file handler
    // parameters { file: { id, ... }, verb, files?: [{ id, ... }] } ("open with"): both are read, the ids merged.
    private sealed record Parameters(List<string>? Ids, string? FolderId, List<string>? Suggestions, int? PostId,
        FileRefJson? File = null, List<FileRefJson>? Files = null, string? Verb = null)
    {
        public IEnumerable<string> AllIds() =>
            (Ids ?? []).Concat((Files ?? []).Select(f => f.Id ?? "")).Append(File?.Id ?? "");
    }

    private sealed record FileRefJson(string? Id, string? Name = null, string? MimeType = null);

    /// <summary>Arabic first: the platform's default language.</summary>
    private static readonly (string Code, string Name)[] Languages = [("ar", "العربية"), ("en", "English")];

    private bool _loading = true;
    private List<MediaDto> _files = [];
    private List<string> _suggestions = [];
    private int? _postId;
    private string _language = "ar";
    private readonly Dictionary<string, TextForm> _texts = new() { ["ar"] = new(), ["en"] = new() };
    private List<MediaKeywordDto> _keywords = [];
    private List<MediaChangeDto>? _history;

    // Several files: keywords to add to all, and the ones they have (with how many files have each) to remove.
    private readonly List<MediaKeywordDto> _add = [];
    private List<MediaKeywordDto> _existing = [];
    private Dictionary<int, int> _existingCount = [];
    private readonly HashSet<int> _remove = [];

    private bool CanSave => _files.Count == 1 ? _files[0].CanEdit : _files.Any(f => f.CanEdit);

    protected override async Task OnInitializedAsync()
    {
        var parameters = Dialog.GetParameters<Parameters>();
        var ids = (parameters?.AllIds() ?? []).Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();
        _suggestions = parameters?.Suggestions?.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().Take(20).ToList() ?? [];
        _postId = parameters?.PostId is > 0 ? parameters.PostId : null;
        _language = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? "en" : "ar";
        await RunAsync(async () =>
        {
            _files = ids.Count == 0 ? [] : [.. await Api.GetFilesAsync(new FilesRequest { FileIds = ids })];
        }, toast: false);
        if (_files.Count == 1)
        {
            var file = _files[0];
            foreach (var text in file.Texts)
                if (_texts.TryGetValue(text.Language, out var form)) form.From(text);
            _keywords = [.. file.Keywords];
        }
        else if (_files.Count > 1)
        {
            var all = _files.SelectMany(f => f.Keywords).ToList();
            _existingCount = all.GroupBy(k => k.ConceptId).ToDictionary(g => g.Key, g => g.Count());
            _existing = [.. all.GroupBy(k => k.ConceptId).Select(g => g.First()).OrderBy(NameOf)];
        }
        _loading = false;
    }

    private bool HasText(string language) => _texts[language].HasAny;

    private string NameOf(MediaKeywordDto k) =>
        (_language == "ar" ? k.NameAr ?? k.NameEn : k.NameEn ?? k.NameAr) ?? $"#{k.ConceptId}";

    private void ToggleRemove(int conceptId)
    {
        if (!_remove.Remove(conceptId)) _remove.Add(conceptId);
    }

    /// <summary>Keywords' picker: concepts only (a name that is not one yet is added there, with its Wikidata link).</summary>
    private async Task ChooseKeywordsAsync()
    {
        var current = _files.Count == 1 ? _keywords : _add;
        DialogResult result;
        try
        {
            result = await Dialogs.ShowAsync(MediaDialogs.PickConcepts, new
            {
                multiple = true,
                selected = current.Select(k => k.ConceptId.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
                language = _language,
                suggestions = _suggestions.Count > 0 ? _suggestions : null,
            });
        }
        catch (ModuleDialogException ex)
        {
            Error = L["Keywords are chosen from the Keywords module, which is not available: {0}", ex.Message];
            return;
        }
        if (result.Canceled || result.As<PickedConcepts>() is not { } picked) return;
        var chosen = picked.Concepts ?? [];
        var next = new List<MediaKeywordDto>();
        foreach (var c in chosen)
        {
            if (!int.TryParse(c.Id, out var id)) continue;
            // Keep the names already known in both languages; the server stores both from Keywords on save.
            var known = current.FirstOrDefault(k => k.ConceptId == id);
            next.Add(known ?? new MediaKeywordDto
            {
                ConceptId = id,
                NameAr = _language == "ar" ? c.Name : null,
                NameEn = _language == "en" ? c.Name : null,
            });
        }
        current.Clear();
        current.AddRange(next);
    }

    /// <summary>A proposed text the editor used: into the form, on that language's tab (saved with Save).</summary>
    private void UseText(AiSuggestions.TextUse use)
    {
        if (!_texts.TryGetValue(use.Language, out var form)) return;
        switch (use.Field)
        {
            case "description": form.Description = use.Value; break;
            case "altText": form.AltText = use.Value; break;
            case "caption": form.Caption = use.Value; break;
            default: return;
        }
        _language = use.Language;
    }

    /// <summary>The form's texts now, saved or not, for "Suggest with AI".</summary>
    private IReadOnlyList<AiSuggestions.FormText> FormTexts() =>
        [.. Languages.Select(l => _texts[l.Code] is var t
            ? new AiSuggestions.FormText(l.Code, t.Description, t.AltText, t.Caption, t.Credit) : null!)];

    private void AddKeywords(IReadOnlyList<MediaKeywordDto> keywords)
    {
        foreach (var k in keywords)
            if (_keywords.All(x => x.ConceptId != k.ConceptId)) _keywords.Add(k);
    }

    /// <summary>The names "Suggest with AI" proposed, offered first in Keywords' picker.</summary>
    private void AddNames(IReadOnlyList<string> names) =>
        _suggestions = [.. names.Concat(_suggestions).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).Take(20)];

    private async Task LoadHistoryAsync()
    {
        if (_history is not null || _files.Count != 1) return;
        await RunAsync(async () => _history = [.. await Api.HistoryAsync(_files[0].FileId, 50)], toast: false);
    }

    private async Task SaveAsync()
    {
        if (_files.Count == 1)
        {
            var file = _files[0];
            MediaDto? saved = null;
            var ok = await RunAsync(async () => saved = await Api.DescribeAsync(file.FileId, new DescribeRequest
            {
                Version = file.Version,
                Texts = [.. Languages.Select(l => _texts[l.Code].To(l.Code))],
                ConceptIds = [.. _keywords.Select(k => k.ConceptId)],
            }));
            if (ok) Dialog.Close(new { changed = new[] { file.FileId.ToString() } });
            return;
        }

        if (_add.Count == 0 && _remove.Count == 0)
        {
            Error = L["Choose keywords to add, or mark keywords to remove."];
            return;
        }
        BulkResult? bulk = null;
        var done = await RunAsync(async () => bulk = await Api.ChangeKeywordsAsync(new KeywordsRequest
        {
            FileIds = [.. _files.Where(f => f.CanEdit).Select(f => f.FileId)],
            Add = [.. _add.Select(k => k.ConceptId)],
            Remove = [.. _remove],
        }));
        if (!done || bulk is null) return;
        if (bulk.Skipped.Count > 0) await MudTail.ToastAsync(L["{0} files changed, {1} skipped.", bulk.Changed.Count, bulk.Skipped.Count], "warning");
        else await MudTail.ToastAsync(L["{0} files changed.", bulk.Changed.Count], "success");
        Dialog.Close(new { changed = bulk.Changed.Select(g => g.ToString()).ToArray() });
    }

    private string KindText(MediaKind kind) => kind switch
    {
        MediaKind.Image => L["Image"],
        MediaKind.Video => L["Video"],
        MediaKind.Audio => L["Audio"],
        MediaKind.Document => L["Document"],
        _ => L["File"],
    };

    /// <summary>A history field ("description:ar", "keyword-added:12") as people read it.</summary>
    private string FieldText(string field)
    {
        var (name, arg) = field.IndexOf(':') is var i and > 0 ? (field[..i], field[(i + 1)..]) : (field, "");
        var language = arg == "ar" ? "العربية" : arg == "en" ? "English" : arg;
        return name switch
        {
            "description" => L["description ({0})", language],
            "alt" => L["alt text ({0})", language],
            "caption" => L["caption ({0})", language],
            "credit" => L["credit ({0})", language],
            "keyword-added" => L["keyword added"],
            "keyword-removed" => L["keyword removed"],
            "licence" => L["licence"],
            "licence-note" => L["licence note"],
            "rights-holder" => L["rights holder"],
            "rights-source" => L["source"],
            "credit-required" => L["credit requirement"],
            "restrictions" => L["usage restrictions"],
            "valid-from" => L["valid from"],
            "expires" => L["valid until"],
            "withdrawn" => L["withdrawn"],
            "withdrawn-version" => L["version {0} withdrawn", arg],
            "reason" => TakedownTexts.Reason(L, arg),
            _ => field,
        };
    }

    /// <summary>The texts of one language being edited.</summary>
    private sealed class TextForm
    {
        public string? Description { get; set; }
        public string? AltText { get; set; }
        public string? Caption { get; set; }
        public string? Credit { get; set; }

        public bool HasAny => !string.IsNullOrWhiteSpace(Description) || !string.IsNullOrWhiteSpace(AltText)
                              || !string.IsNullOrWhiteSpace(Caption) || !string.IsNullOrWhiteSpace(Credit);

        public void From(MediaTextDto t) => (Description, AltText, Caption, Credit) = (t.Description, t.AltText, t.Caption, t.Credit);

        public MediaTextValues To(string language) => new()
        {
            Language = language, Description = Description, AltText = AltText, Caption = Caption, Credit = Credit,
        };
    }

    /// <summary>What Keywords' picker answers (the part read here).</summary>
    private sealed record PickedConcepts(List<PickedConcept>? Concepts);

    private sealed record PickedConcept(string Id, string Name, string? Type);
}
