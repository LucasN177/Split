using Split.Core.Interfaces.Infrastructure;
using Split.Core.Interfaces.Services;
using Split.Core.Models;
using Split.Infrastructure;

namespace Split.Services;

/// <summary>
/// Warteschlange für offline erfasste Änderungen (Ausgaben und Zahlungen anlegen, bearbeiten, löschen).
/// Sobald wieder eine Verbindung besteht, werden sie in Erfassungsreihenfolge übertragen.
/// Die Warteschlange gehört dem jeweiligen Benutzer und bleibt beim Abmelden erhalten.
/// </summary>
public class OfflineSyncService
{
    private const string LegacyOutboxKey = "outbox";

    private readonly LocalStore _store;
    private readonly IExpenseRepository _expenseRepository;
    private readonly IReceiptRepository _receiptRepository;
    private readonly IAuthService _authService;
    private readonly ConnectivityService _connectivity;
    private bool _syncing;

    public OfflineSyncService(
        LocalStore store,
        IExpenseRepository expenseRepository,
        IReceiptRepository receiptRepository,
        IAuthService authService,
        ConnectivityService connectivity)
    {
        _store = store;
        _expenseRepository = expenseRepository;
        _receiptRepository = receiptRepository;
        _authService = authService;
        _connectivity = connectivity;

        _connectivity.StatusChanged += async online =>
        {
            if (online) await Sync();
        };

        // Nach dem Anmelden die Änderungen dieses Benutzers übertragen
        _authService.AuthStateChanged += () =>
        {
            Changed?.Invoke(0);
            if (_authService.IsAuthenticated)
                _ = Sync();
        };
    }

    private string? OutboxKey => _authService.CurrentUser?.Id is { } userId ? KeyFor(userId) : null;

    /// <summary>Wartende Änderungen des angemeldeten Benutzers.</summary>
    public IReadOnlyList<PendingOperation> Pending => Read();

    /// <summary>Wird ausgelöst, wenn sich die Warteschlange ändert oder synchronisiert wurde. Parameter: Anzahl synchronisierter Einträge.</summary>
    public event Action<int>? Changed;

    public void Enqueue(PendingOperation operation)
    {
        var outbox = Read();
        outbox.Add(operation);
        Write(outbox);
        Changed?.Invoke(0);
    }

    /// <summary>Verwirft eine wartende Änderung (z.B. wenn sie dauerhaft nicht übertragen werden kann).</summary>
    public void Discard(string operationId)
    {
        Write(Read().Where(o => o.Id != operationId).ToList());
        Changed?.Invoke(0);
    }

    /// <summary>
    /// Überträgt alle wartenden Änderungen. Gibt die Anzahl erfolgreich übertragener Einträge zurück.
    /// Läuft bereits eine Übertragung, wird deren Ergebnis abgewartet.
    /// </summary>
    public Task<int> Sync()
    {
        if (_running is { IsCompleted: false } running)
            return running;
        return _running = SyncCore();
    }

    /// <summary>Wartet, bis eine laufende Übertragung abgeschlossen ist (z.B. vor dem Abmelden).</summary>
    public Task WaitForIdle() => _running ?? Task.CompletedTask;

    private Task<int>? _running;

    private async Task<int> SyncCore()
    {
        // Benutzer und Schlüssel festhalten: Meldet sich währenddessen jemand ab oder ein anderer an,
        // darf weder dessen Warteschlange verändert noch mit dessen Anmeldung übertragen werden.
        var userId = _authService.CurrentUser?.Id;
        if (_syncing || !_connectivity.IsOnline || userId is null) return 0;
        // Nach längerer Offline-Zeit ist das Token abgelaufen – erst erneuern
        await _authService.EnsureFreshSession();
        if (_authService.CurrentUser?.Id != userId) return 0;
        var key = KeyFor(userId);
        var snapshot = Read(key);
        if (snapshot.Count == 0) return 0;

        _syncing = true;
        var done = new HashSet<string>();
        var errors = new Dictionary<string, string>();
        try
        {
            foreach (var operation in snapshot)
            {
                if (_authService.CurrentUser?.Id != userId || !_connectivity.IsOnline)
                    break;
                // In der Zwischenzeit verworfen?
                if (Read(key).All(o => o.Id != operation.Id))
                    continue;

                var error = await Process(operation);
                if (error is null)
                    done.Add(operation.Id);
                else
                    errors[operation.Id] = error;
            }

            // Neu lesen: Während der Übertragung erfasste Einträge dürfen nicht verloren gehen
            var outbox = Read(key).Where(o => !done.Contains(o.Id)).ToList();
            foreach (var operation in outbox)
            {
                if (errors.TryGetValue(operation.Id, out var error))
                    operation.LastError = error;
            }
            _store.Set(key, outbox);
        }
        finally
        {
            _syncing = false;
        }

        Changed?.Invoke(done.Count);
        return done.Count;
    }

    private async Task<string?> Process(PendingOperation operation)
    {
        switch (operation.Type)
        {
            case PendingOperation.ExpenseType when operation.Expense is not null:
            {
                var isNew = string.IsNullOrEmpty(operation.Expense.Id);
                var result = await _expenseRepository.SaveExpense(operation.Expense, operation.Shares ?? [], isNew ? operation.Id : null);
                if (!result.IsSuccess)
                    return result.ErrorMessage ?? "Fehler";
                if (!string.IsNullOrEmpty(operation.ObsoleteReceiptPath))
                    await _receiptRepository.Delete(operation.ObsoleteReceiptPath);
                return null;
            }
            case PendingOperation.ExpenseDeleteType when operation.Expense is not null:
            {
                var result = await _expenseRepository.DeleteExpense(operation.Expense.Id);
                if (!result.IsSuccess)
                    return result.ErrorMessage ?? "Fehler";
                if (!string.IsNullOrEmpty(operation.Expense.ReceiptPath))
                    await _receiptRepository.Delete(operation.Expense.ReceiptPath);
                return null;
            }
            case PendingOperation.SettlementType when operation.Settlement is not null:
            {
                if (!string.IsNullOrEmpty(operation.Settlement.Id))
                {
                    var update = await _expenseRepository.UpdateSettlement(operation.Settlement);
                    return update.IsSuccess ? null : update.ErrorMessage ?? "Fehler";
                }

                operation.Settlement.ClientRef = operation.Id;
                var result = await _expenseRepository.AddSettlement(operation.Settlement);
                return result.IsSuccess ? null : result.ErrorMessage ?? "Fehler";
            }
            case PendingOperation.SettlementDeleteType when operation.Settlement is not null:
            {
                var result = await _expenseRepository.DeleteSettlement(operation.Settlement.Id);
                return result.IsSuccess ? null : result.ErrorMessage ?? "Fehler";
            }
            default:
                return "Unbekannte Änderung";
        }
    }

    private static string KeyFor(string userId) => $"outbox.{userId}";

    private List<PendingOperation> Read() => OutboxKey is { } key ? Read(key) : [];

    private List<PendingOperation> Read(string key)
    {
        var outbox = _store.Get<List<PendingOperation>>(key) ?? [];

        // Warteschlange aus älteren Versionen (ohne Benutzerbezug) übernehmen
        if (_store.Get<List<PendingOperation>>(LegacyOutboxKey) is { Count: > 0 } legacy)
        {
            outbox.AddRange(legacy.Where(l => outbox.All(o => o.Id != l.Id)));
            _store.Set(key, outbox);
            _store.Remove(LegacyOutboxKey);
        }
        return outbox;
    }

    private void Write(List<PendingOperation> outbox)
    {
        if (OutboxKey is { } key)
            _store.Set(key, outbox);
    }
}
