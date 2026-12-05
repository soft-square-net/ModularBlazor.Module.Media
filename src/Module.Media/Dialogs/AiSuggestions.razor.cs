using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Dialogs;

/// <summary>
/// "Suggest with AI" in the Describe dialog, over Module.Ai's <c>/api/ai/media</c> routes (the gateway, as the user; no
/// reference to Module.Ai: the routes and JSON shapes are the contract). Shown only when Ai says it can serve the user
/// (<c>GET /api/ai/media/availability</c>; Ai not installed: hidden). A suggestion is a job: started with
/// <c>POST /api/ai/media/describe</c>, followed with <c>GET /api/ai/jobs/{id}</c> and read with
/// <c>GET /api/ai/jobs/{id}/result</c>. Each proposed text is used one at a time (or all at once) into the dialog's form;
/// keyword matches are ticked and added, new names are created with Keywords' create-concept dialog. Nothing is saved
/// here: the dialog's Save does that.
/// </summary>
public partial class AiSuggestions : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan GiveUp = TimeSpan.FromMinutes(4);

    [Parameter, EditorRequired] public Guid FileId { get; set; }

    /// <summary>The post the file is being described for (its title is context for drafts).</summary>
    [Parameter] public int? PostId { get; set; }

    /// <summary>Whether the dialog has an alt text field (images and videos).</summary>
    [Parameter] public bool HasAltText { get; set; }

    /// <summary>The concepts the file has in the form now: matches of these are not offered.</summary>
    [Parameter] public IReadOnlyCollection<int> Kept { get; set; } = [];

    /// <summary>The texts in the form now (saved or not): the assistant translates and keeps what was typed.</summary>
    [Parameter] public Func<IReadOnlyList<FormText>>? Texts { get; set; }

    [Parameter] public EventCallback<TextUse> OnUse { get; set; }

    [Parameter] public EventCallback<IReadOnlyList<MediaKeywordDto>> OnKeywords { get; set; }

    /// <summary>The proposed keyword names, for the dialog to offer in Keywords' picker.</summary>
    [Parameter] public EventCallback<IReadOnlyList<string>> OnNames { get; set; }

    private readonly CancellationTokenSource _gone = new();
    private CancellationTokenSource? _run;
    private bool _available;
    private string? _jobId;
    private bool _running;
    private string? _problem;
    private string? _note;
    private List<FieldWire> _fields = [];
    private List<CandidateRow> _candidates = [];
    private bool _matched;
    private bool _asked;

    private static string Culture => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? "en" : "ar";

    protected override async Task OnInitializedAsync()
    {
        try
        {
            using var response = await Http.GetAsync("api/ai/media/availability", _gone.Token);
            _available = response.IsSuccessStatusCode
                         && (await response.Content.ReadFromJsonAsync<AvailabilityWire>(Json, _gone.Token))?.Available == true;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException or OperationCanceledException)
        {
            _available = false; // no Ai, or it cannot be asked: no button
        }
    }

    private HttpClient Http => HttpClients.CreateClient(HttpClientNames.WebApi);

    private async Task SuggestAsync()
    {
        _run?.Cancel();
        _run = CancellationTokenSource.CreateLinkedTokenSource(_gone.Token);
        var ct = _run.Token;
        (_running, _problem, _note, _asked) = (true, null, null, true);
        _fields = [];
        _candidates = [];
        StateHasChanged();
        try
        {
            using (var start = await Http.PostAsJsonAsync("api/ai/media/describe",
                       new { fileId = FileId, culture = Culture, postId = PostId, texts = Texts?.Invoke() }, Json, ct))
            {
                if (!start.IsSuccessStatusCode)
                {
                    _problem = await ProblemAsync(start, ct);
                    return;
                }
                _jobId = (await start.Content.ReadFromJsonAsync<StartedWire>(Json, ct))?.JobId;
            }
            if (_jobId is null) { _problem = L["The assistant did not start."]; return; }

            var until = DateTimeOffset.UtcNow + GiveUp;
            JobWire? job = null;
            while (DateTimeOffset.UtcNow < until)
            {
                await Task.Delay(Poll, ct);
                job = await Http.GetFromJsonAsync<JobWire>($"api/ai/jobs/{_jobId}?after=0", Json, ct);
                if (job?.Status is "done" or "failed" or "cancelled") break;
            }

            switch (job?.Status)
            {
                case "done":
                    Show(await Http.GetFromJsonAsync<ResultWire>($"api/ai/jobs/{_jobId}/result", Json, ct));
                    if (_candidates.Count > 0) await OnNames.InvokeAsync([.. _candidates.Select(c => c.Label)]);
                    break;
                case "failed":
                    _problem = job.Error is { Length: > 0 } error ? L["The assistant could not help: {0}", error] : L["The assistant could not help."];
                    break;
                case "cancelled":
                    break;
                default:
                    _problem = L["The assistant is taking too long. Try again later."];
                    await CancelJobAsync();
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // stopped, or the dialog closed
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException)
        {
            _problem = L["The assistant could not be reached: {0}", e.Message];
        }
        finally
        {
            _running = false;
            if (!_gone.IsCancellationRequested) StateHasChanged();
        }
    }

    private void Show(ResultWire? result)
    {
        if (result is null) return;
        var notes = new List<string>();
        foreach (var patch in result.Patches ?? [])
        {
            if (patch.Target == "media" && patch.Media is { } media)
                _fields = [.. (media.Fields ?? []).Where(f => f.Field != "altText" || HasAltText)];
            else if (patch.Target == "keywords" && patch.Keywords is { } keywords)
            {
                _matched = keywords.Matched;
                _candidates = [.. (keywords.Candidates ?? [])
                    .Select(c => new CandidateRow(c.Label, c.Matches?.FirstOrDefault(), c.Exact))
                    .Where(c => c.Match is null || !Kept.Contains(c.Match.Id))];
                foreach (var c in _candidates) c.Ticked = c.Exact;
            }
            if (patch.Rationale is { Length: > 0 } && patch.Target == "media" && _fields.Any(f => f.Basis == "draft"))
                notes.Add(L["Drafts are written from the file's name, folders and post: check them before saving."]);
        }
        if (result.Note is { Length: > 0 } note) notes.Add(note);
        if (_fields.Count == 0 && _candidates.Count == 0)
            notes.Add(result.Issues?.Any(i => i.Code == "written") == true
                ? L["Nothing to suggest: every text is written in both languages."]
                : L["The assistant proposed nothing for this file. Write a description in one language and try again; a larger AI model may also do better."]);
        _note = notes.Count == 0 ? null : string.Join(" ", notes);
    }

    private async Task StopAsync()
    {
        _run?.Cancel();
        await CancelJobAsync();
    }

    private async Task CancelJobAsync()
    {
        if (_jobId is null) return;
        try { using var _ = await Http.PostAsync($"api/ai/jobs/{_jobId}/cancel", null, _gone.Token); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
    }

    private async Task UseAsync(FieldWire field)
    {
        await OnUse.InvokeAsync(new TextUse(field.Field, field.Language, field.Value));
        _fields.Remove(field);
    }

    private async Task UseAllAsync()
    {
        foreach (var field in _fields.ToList()) await UseAsync(field);
    }

    /// <summary>The ticked names that have a concept become keywords (with the concept's name in the editor's language).</summary>
    private async Task AddTickedAsync()
    {
        var ticked = _candidates.Where(c => c.Ticked && c.Match is not null).ToList();
        if (ticked.Count == 0) return;
        await OnKeywords.InvokeAsync([.. ticked.Select(c => Keyword(c.Match!.Id, c.Match.Name))]);
        foreach (var c in ticked) _candidates.Remove(c);
    }

    /// <summary>Keywords' create-concept dialog for a new name (it may also find the concept already there).</summary>
    private async Task CreateAsync(CandidateRow candidate)
    {
        DialogResult result;
        try
        {
            result = await Dialogs.ShowAsync(MediaDialogs.CreateConcept, new { name = candidate.Label, language = Culture });
        }
        catch (ModuleDialogException ex)
        {
            _problem = L["Keywords are chosen from the Keywords module, which is not available: {0}", ex.Message];
            return;
        }
        if (result.Canceled || result.As<CreatedWire>() is not { } created) return;
        var keywords = (created.Concepts ?? [])
            .Select(c => IdOf(c.Id) is { } id ? Keyword(id, c.Name) : null)
            .OfType<MediaKeywordDto>()
            .ToList();
        if (keywords.Count == 0) return;
        await OnKeywords.InvokeAsync(keywords);
        _candidates.Remove(candidate);
    }

    /// <summary>A concept id, as a string (Keywords' dialogs) or a number.</summary>
    private static int? IdOf(JsonElement id) => id.ValueKind switch
    {
        JsonValueKind.Number when id.TryGetInt32(out var n) => n,
        JsonValueKind.String when int.TryParse(id.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
        _ => null,
    };

    private static MediaKeywordDto Keyword(int id, string? name) => new()
    {
        ConceptId = id,
        NameAr = Culture == "ar" ? name : null,
        NameEn = Culture == "en" ? name : null,
    };

    private async Task<string> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.ServiceUnavailable) return L["No AI model can take this now. Try again later."];
        if (response.StatusCode == HttpStatusCode.Forbidden) return L["You may not use the assistant."];
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemWire>(Json, ct);
            if (problem?.Detail is { Length: > 0 } detail) return detail;
            if (problem?.Title is { Length: > 0 } title) return title;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException) { }
        return L["The assistant could not help: {0}", (int)response.StatusCode];
    }

    private string FieldText(string field) => field switch
    {
        "description" => L["Description"],
        "altText" => L["Alt text"],
        "caption" => L["Caption"],
        _ => field,
    };

    private string BasisText(string basis) => basis == "translation" ? L["Translation"] : L["Draft"];

    private static string LanguageText(string language) => language == "ar" ? "العربية" : language == "en" ? "English" : language;

    public void Dispose()
    {
        _gone.Cancel();
        _run?.Dispose();
        _gone.Dispose();
    }

    /// <summary>One language's texts in the form, as Module.Ai reads them.</summary>
    public sealed record FormText(string Language, string? Description, string? AltText, string? Caption, string? Credit);

    /// <summary>A proposed text the editor chose to use.</summary>
    public sealed record TextUse(string Field, string Language, string Value);

    private sealed class CandidateRow(string label, MatchWire? match, bool exact)
    {
        public string Label { get; } = label;
        public MatchWire? Match { get; } = match;
        public bool Exact { get; } = exact;
        public bool Ticked { get; set; }
    }

    private sealed record AvailabilityWire(bool Available, string? Reason);

    private sealed record StartedWire(string? JobId);

    private sealed record JobWire(string? Status, string? Error);

    private sealed record ResultWire(List<PatchWire>? Patches, List<IssueWire>? Issues, string? Note);

    private sealed record IssueWire(string? Code, string? Message);

    private sealed record PatchWire(string? Target, MediaPatchWire? Media, KeywordsPatchWire? Keywords, string? Rationale);

    private sealed record MediaPatchWire(List<FieldWire>? Fields);

    private sealed record FieldWire(string Field, string Language, string Value, string Basis);

    private sealed record KeywordsPatchWire(List<CandidateWire>? Candidates, bool Matched);

    private sealed record CandidateWire(string Label, List<MatchWire>? Matches, bool Exact);

    private sealed record MatchWire(int Id, string Name, string? Type);

    private sealed record CreatedWire(List<CreatedConcept>? Concepts);

    private sealed record CreatedConcept(JsonElement Id, string? Name);

    private sealed record ProblemWire(string? Title, string? Detail);
}
