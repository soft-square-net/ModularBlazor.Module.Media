using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Module.Media.Dialogs;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Rights;

public partial class RightsDialog
{
    [CascadingParameter] public IDialogReference Dialog { get; set; } = default!;

    /// <summary>
    /// The caller's parameters (web JSON): <c>{ id }</c>, <c>{ ids: [id] }</c> or the platform's file handler parameters
    /// <c>{ file: { id } }</c>; the first id is the file.
    /// </summary>
    private sealed record Parameters(string? Id, List<string>? Ids, FileRefJson? File);

    private sealed record FileRefJson(string? Id);

    /// <summary>The server's default warning period, shown in the help text (the state itself comes from the server).</summary>
    private const int WarningDays = 30;

    private bool _loading = true;
    private MediaDto? _file;
    private readonly RightsForm _form = new();

    private bool CanSave => _file is not null && RightsTexts.Of(_file).CanManage;

    protected override async Task OnInitializedAsync()
    {
        var parameters = Dialog.GetParameters<Parameters>();
        var raw = parameters?.Id ?? parameters?.File?.Id ?? parameters?.Ids?.FirstOrDefault();
        if (Guid.TryParse(raw, out var id))
        {
            await RunAsync(async () => _file = (await Api.GetFilesAsync(new FilesRequest { FileIds = [id] })).FirstOrDefault(), toast: false);
            if (_file is not null) _form.Load(RightsTexts.Of(_file));
        }
        _loading = false;
    }

    private async Task SaveAsync()
    {
        if (_file is not { } file) return;
        if (_form.From is { } from && _form.Until is { } until && until < from)
        {
            Error = L["The last valid day must not come before the first."];
            return;
        }
        var ok = await RunAsync(async () => await Api.SetRightsAsync(file.FileId, new RightsRequest { Version = file.Version, Rights = _form.To() }));
        if (ok) Dialog.Close(new { changed = new[] { file.FileId.ToString() } });
    }

    /// <summary>The rights being edited; days, not instants (see <see cref="RightsTexts"/>).</summary>
    private sealed class RightsForm
    {
        public RightsLicence Licence { get; set; }
        public string? LicenceNote { get; set; }
        public string? Holder { get; set; }
        public string? Source { get; set; }
        /// <summary>"" not recorded, "required", "optional".</summary>
        public string Credit { get; set; } = "";
        public string? Restrictions { get; set; }
        public DateTime? From { get; set; }
        public DateTime? Until { get; set; }

        public void Load(MediaRightsDto r)
        {
            (Licence, LicenceNote, Holder, Source, Restrictions) = (r.Licence, r.LicenceNote, r.Holder, r.Source, r.Restrictions);
            Credit = r.CreditRequired switch { true => "required", false => "optional", _ => "" };
            From = RightsTexts.FromDay(r.ValidFrom);
            Until = RightsTexts.UntilDay(r.ExpiresAt);
        }

        public MediaRightsValues To() => new()
        {
            Licence = Licence,
            LicenceNote = LicenceNote,
            Holder = Holder,
            Source = Source,
            CreditRequired = Credit switch { "required" => true, "optional" => false, _ => null },
            Restrictions = Restrictions,
            ValidFrom = RightsTexts.FromInstant(From),
            ExpiresAt = RightsTexts.UntilInstant(Until),
        };
    }
}
