using System.Text.Json;
using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Dialogs;

public partial class PickAssetDialog
{
    [CascadingParameter] public IDialogReference Dialog { get; set; } = default!;

    /// <summary>The caller's parameters (web JSON), as Storage's pick-files reads them.</summary>
    private sealed record Parameters(bool? Multiple, JsonElement? Accept, string? FolderId, bool? PublicOnly, List<string>? Selected, List<string>? Suggestions);

    private bool _multiple;
    private bool _publicOnly;
    private bool _canBrowse;
    private Guid? _folderId;
    private List<string> _accept = [];
    private List<MediaKind>? _kinds;
    private List<string> _suggestions = [];
    private readonly List<MediaDto> _chosen = [];
    private readonly HashSet<Guid> _chosenIds = [];

    protected override void OnInitialized()
    {
        var parameters = Dialog.GetParameters<Parameters>();
        _multiple = parameters?.Multiple == true;
        _publicOnly = parameters?.PublicOnly == true;
        _folderId = Guid.TryParse(parameters?.FolderId, out var folder) ? folder : null;
        _accept = AssetRules.AcceptList(parameters?.Accept);
        _kinds = AssetRules.KindsOf(_accept);
        _suggestions = parameters?.Suggestions?.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().Take(20).ToList() ?? [];
        try { _canBrowse = Dialogs.FindProviders(PickerCapabilities.Asset).Any(d => d.Id == MediaDialogs.StoragePickFiles); }
        catch (Exception) { _canBrowse = false; }
    }

    private string? Refuse(MediaDto file) => AssetRules.Refusal(file, _accept) switch
    {
        AssetRefusal.Withdrawn => L["Withdrawn"].Value,
        AssetRefusal.Infected => L["Infected: quarantined"].Value,
        AssetRefusal.NotChecked => L["Waiting for the virus check"].Value,
        AssetRefusal.NotAccepted => L["Not a file this asks for."].Value,
        _ => null,
    };

    private void Choose(MediaDto file)
    {
        if (!_multiple)
        {
            _chosen.Clear();
            _chosen.Add(file);
            Done();
            return;
        }
        if (_chosenIds.Remove(file.FileId)) _chosen.RemoveAll(c => c.FileId == file.FileId);
        else
        {
            _chosenIds.Add(file.FileId);
            _chosen.Add(file);
        }
    }

    private void Done() => Dialog.Close(AssetRules.Result(_chosen, Gateway()));

    /// <summary>Storage's picker, with the caller's parameters; its answer is this dialog's.</summary>
    private async Task BrowseAsync()
    {
        DialogResult result;
        try { result = await Dialogs.ShowAsync(MediaDialogs.StoragePickFiles, Dialog.GetParameters<JsonElement?>()); }
        catch (ModuleDialogException ex)
        {
            await MudTail.ToastAsync(ex.Message, "error");
            return;
        }
        if (!result.Canceled) Dialog.Close(result.Data);
    }

    private string Gateway() => HttpClients.CreateClient(HttpClientNames.WebApi).BaseAddress?.ToString() ?? "/";
}
