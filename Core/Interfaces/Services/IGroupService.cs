using Split.Core.Interfaces.Response;
using Split.Core.Models;
using Split.Core.Models.Balances;
using Split.Core.Models.Database;

namespace Split.Core.Interfaces.Services;

public interface IGroupService
{
    /// <summary>Zuletzt geladene Gruppen des Benutzers (z.B. für das Navigationsmenü).</summary>
    public IReadOnlyList<GroupDto> Groups { get; }

    /// <summary>Wird ausgelöst, wenn sich die Gruppenliste geändert hat.</summary>
    public event Action? GroupsChanged;

    public Task<IResponse<List<GroupDto>>> LoadGroups();

    public Task<IResponse<GroupDto>> CreateGroup(GroupDto group);

    /// <summary>Speichert Name und Beschreibung.</summary>
    public Task<IResponse> UpdateGroup(GroupDto group);

    /// <summary>Ändert die Währung und rechnet alle Beträge um: 1 alte Währung = <paramref name="rate"/> neue Währung.</summary>
    public Task<IResponse> ChangeCurrency(string groupId, string currency, decimal rate);

    /// <summary>Übernimmt den Profilnamen in alle Gruppen des Benutzers.</summary>
    public Task<IResponse> SyncDisplayName();

    public Task<IResponse> DeleteGroup(string groupId);

    /// <summary>
    /// Lädt alle Daten einer Gruppe und legt fällige wiederkehrende Ausgaben an.
    /// Ohne Verbindung wird der zuletzt gespeicherte Stand geliefert (<see cref="GroupDetails.IsFromCache"/>).
    /// </summary>
    public Task<IResponse<GroupDetails>> GetGroupDetails(string groupId);

    /// <summary>Fügt ein Mitglied hinzu – per Benutzername (registrierter Benutzer) oder als reiner Name.</summary>
    public Task<IResponse<GroupMemberDto>> AddMember(string groupId, string name, bool isUsername);

    public Task<IResponse> RenameMember(string memberId, string displayName);

    public Task<IResponse> RemoveMember(GroupDetails details, string memberId);

    public Task<IResponse> LeaveGroup(string groupId);

    public Task<IResponse<InviteInfo>> GetInvite(string inviteCode);

    public Task<IResponse<string>> JoinGroup(string inviteCode, string? memberId);

    public Task<IResponse<string>> RegenerateInvite(string groupId);

    public Task<IResponse> DeleteMyData();

    public Task<IResponse<DashboardOverview>> GetDashboard();
}
