using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.WebApi.Modules.Media.Client;

namespace soft.square.net.Module.Media.Takedown;

public partial class WithdrawDialog
{
    [CascadingParameter] public IDialogReference Dialog { get; set; } = default!;

    /// <summary>The caller's parameters (web JSON): <c>{ id }</c>.</summary>
    private sealed record Parameters(string? Id);

    private bool _loading = true;
    private TakedownInfoDto? _info;
    private bool _oneVersion;
    private int _version;
    private string _reason = "";
    private string? _note;

    private bool WholeWithdrawn => _info?.Withdrawals.Any(w => w.Version is null && w.ReinstatedAt is null) == true;

    private bool CanWithdraw => _info is not null && !WholeWithdrawn;

    protected override async Task OnInitializedAsync()
    {
        if (Guid.TryParse(Dialog.GetParameters<Parameters>()?.Id, out var id))
        {
            await RunAsync(async () => _info = await Api.TakedownInfoAsync(id), toast: false);
            if (_info is not null)
                _version = _info.Versions.Contains(_info.FileVersion) ? _info.FileVersion : _info.Versions.FirstOrDefault();
        }
        _loading = false;
    }

    private async Task WithdrawAsync()
    {
        if (_info is not { } info) return;
        if (!Enum.TryParse<WithdrawalReason>(_reason, out var reason))
        {
            Error = L["Choose a reason for the withdrawal."];
            return;
        }
        var ok = await RunAsync(async () => await Api.WithdrawAsync(info.FileId, new WithdrawFileRequest
        {
            Version = _oneVersion ? _version : null,
            Reason = reason,
            Note = _note,
        }));
        if (ok) Dialog.Close(new { changed = new[] { info.FileId.ToString() } });
    }
}
