using Avalonia.Threading;
using LeagueCompanion.App.Audio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LeagueCompanion.Core.Social;
using LeagueCompanion.Lcu;
using LeagueCompanion.App.Services;

namespace LeagueCompanion.App.ViewModels;

public sealed record InviteRow(PartyInvite Invite)
{
    public string Title => $"{Invite.FromName ?? "Someone"} invited you";

    public string Detail => Invite.Queue.Name;
}

/// <summary>Incoming party invites, shown as cards in the corner of the window.</summary>
public sealed partial class InvitesViewModel : ViewModelBase
{
    private readonly InvitationsService _invitations;
    private readonly HashSet<string> _seen = [];

    public InvitesViewModel(InvitationsService invitations)
    {
        _invitations = invitations;
        var syncFromServiceCoalesced = Ui.Coalesce(SyncFromService);
        _invitations.Changed += syncFromServiceCoalesced;
        SyncFromService();
    }

    /// <summary>Asks the window to come to the front when a new invite arrives.</summary>
    public event Action? AttentionRequested;

    [ObservableProperty]
    public partial IReadOnlyList<InviteRow> Invites { get; set; } = [];

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [RelayCommand]
    private Task AcceptAsync(InviteRow row) => RespondAsync(_invitations.AcceptAsync(row.Invite), "accept");

    [RelayCommand]
    private Task DeclineAsync(InviteRow row) => RespondAsync(_invitations.DeclineAsync(row.Invite), "decline");

    private async Task RespondAsync(Task<LcuResult> action, string verb)
    {
        var result = await action;
        ErrorMessage = result.IsSuccess ? null : $"Couldn't {verb} the invite: {result.Error.Message}";
    }

    private void SyncFromService()
    {
        var pending = _invitations.Pending;
        Invites = pending.Select(i => new InviteRow(i)).ToList();
        if (pending.Count == 0)
            ErrorMessage = null;

        // _seen only grows by one id per invite, so it never needs trimming in practice.
        if (pending.Any(i => _seen.Add(i.Id)))
        {
            Sfx.Play(SoundCue.Invite);
            AttentionRequested?.Invoke();
        }
    }
}
