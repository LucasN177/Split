using Split.Core.Models.Database;

namespace Split.Core.Models;

/// <summary>Offline erfasste Änderung, die beim nächsten Online-Gang synchronisiert wird.</summary>
public class PendingOperation
{
    /// <summary>Neue oder bearbeitete Ausgabe (bearbeitet, wenn <see cref="ExpenseDto.Id"/> gesetzt ist).</summary>
    public const string ExpenseType = "expense";
    public const string ExpenseDeleteType = "expense-delete";

    /// <summary>Neue oder bearbeitete Zahlung (bearbeitet, wenn <see cref="SettlementDto.Id"/> gesetzt ist).</summary>
    public const string SettlementType = "settlement";
    public const string SettlementDeleteType = "settlement-delete";

    /// <summary>Eindeutige ID – wird beim Anlegen auch als client_ref übertragen (Schutz vor Duplikaten).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Type { get; set; } = ExpenseType;
    public string GroupId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public ExpenseDto? Expense { get; set; }
    public List<ExpenseShareDto>? Shares { get; set; }
    public SettlementDto? Settlement { get; set; }

    /// <summary>Beleg, der nach erfolgreicher Übertragung gelöscht wird (beim Bearbeiten entfernt).</summary>
    public string? ObsoleteReceiptPath { get; set; }

    /// <summary>Letzte Fehlermeldung, falls die Synchronisation fehlgeschlagen ist.</summary>
    public string? LastError { get; set; }

    public string TypeLabel => Type switch
    {
        ExpenseType when !string.IsNullOrEmpty(Expense?.Id) => "Ausgabe geändert",
        ExpenseType => "Neue Ausgabe",
        ExpenseDeleteType => "Ausgabe gelöscht",
        SettlementType when !string.IsNullOrEmpty(Settlement?.Id) => "Zahlung geändert",
        SettlementType => "Neue Zahlung",
        SettlementDeleteType => "Zahlung gelöscht",
        _ => "Änderung"
    };
}
