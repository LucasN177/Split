using Split.Core.Interfaces.Response;
using Split.Core.Models.Database;

namespace Split.Core.Interfaces.Services;

/// <summary>Ergebnis beim Speichern: ID der Ausgabe oder Hinweis, dass sie offline vorgemerkt wurde.</summary>
public record SaveResult(string? Id, bool Queued);

public interface IExpenseService
{
    /// <summary>
    /// Speichert eine Ausgabe. <paramref name="inputs"/> enthält je teilnehmendem Mitglied den eingegebenen Wert
    /// passend zu <see cref="ExpenseDto.SplitMode"/> (Betrag, Prozent, Anteile; bei "equal" ignoriert).
    /// Ohne Verbindung wird die Ausgabe (neu oder bearbeitet) für die spätere Synchronisation vorgemerkt.
    /// </summary>
    /// <param name="obsoleteReceiptPath">Bisheriger Beleg, der nach erfolgreichem Speichern gelöscht wird (entfernt oder ersetzt).</param>
    public Task<IResponse<SaveResult>> SaveExpense(ExpenseDto expense, IReadOnlyList<KeyValuePair<string, decimal>> inputs,
        string? obsoleteReceiptPath = null);

    /// <summary>Löscht eine Ausgabe samt Beleg. Ohne Verbindung wird das Löschen vorgemerkt.</summary>
    public Task<IResponse<SaveResult>> DeleteExpense(ExpenseDto expense);

    /// <summary>Löscht einen Beleg aus dem Speicher (z.B. wenn er im Dialog entfernt oder ersetzt wurde).</summary>
    public Task<IResponse> DeleteReceipt(string path);

    public Task<IResponse<SaveResult>> SaveSettlement(SettlementDto settlement);

    /// <summary>Löscht eine Zahlung. Ohne Verbindung wird das Löschen vorgemerkt.</summary>
    public Task<IResponse<SaveResult>> DeleteSettlement(SettlementDto settlement);

    public Task<IResponse> SaveRecurring(RecurringExpenseDto recurring, IReadOnlyList<KeyValuePair<string, decimal>> inputs);

    public Task<IResponse> SetRecurringActive(RecurringExpenseDto recurring, bool active);

    public Task<IResponse> DeleteRecurring(string recurringId);

    public Task<IResponse<string>> UploadReceipt(string groupId, byte[] content, string fileName, string contentType);

    public Task<IResponse<string>> GetReceiptUrl(string path);

    /// <summary>Aktueller Wechselkurs: 1 <paramref name="from"/> = x <paramref name="to"/>.</summary>
    public Task<IResponse<decimal>> GetExchangeRate(string from, string to);
}
