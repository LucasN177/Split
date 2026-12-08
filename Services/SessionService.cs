using MudBlazor;
using Split.Core.Interfaces.Services;

namespace Split.Services;

/// <summary>Abmelden mit allem, was dazugehört: Warnung bei offenen Offline-Änderungen und Push-Abo des Geräts beenden.</summary>
public class SessionService(IAuthService authService, PushService pushService, OfflineSyncService offlineSync)
{
    /// <summary>Fragt bei nicht übertragenen Änderungen nach und meldet ab. Gibt false zurück, wenn abgebrochen wurde.</summary>
    public async Task<bool> Logout(IDialogService dialogService)
    {
        var pending = offlineSync.Pending.Count;
        if (pending > 0)
        {
            var confirmed = await dialogService.ShowMessageBoxAsync("Nicht übertragene Änderungen",
                $"{pending} offline erfasste Änderung(en) wurden noch nicht übertragen. Sie bleiben auf diesem Gerät gespeichert " +
                "und werden übertragen, sobald du dich wieder anmeldest und online bist.",
                yesText: "Trotzdem abmelden", cancelText: "Abbrechen");
            if (confirmed != true)
                return false;
        }

        // Eine laufende Übertragung noch mit der aktuellen Anmeldung abschließen
        await offlineSync.WaitForIdle();
        await pushService.UnsubscribeOnLogout();
        await authService.Logout();
        return true;
    }
}
