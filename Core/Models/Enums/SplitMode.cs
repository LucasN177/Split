namespace Split.Core.Models.Enums;

/// <summary>Aufteilungsarten einer Ausgabe (so in der Datenbank gespeichert).</summary>
public static class SplitMode
{
    public const string Equal = "equal";
    public const string Amount = "amount";
    public const string Percent = "percent";
    public const string Shares = "shares";

    public static string Label(string mode) => mode switch
    {
        Amount => "Beträge",
        Percent => "Prozent",
        Shares => "Anteile",
        _ => "Gleichmäßig"
    };
}

/// <summary>Wiederholungsintervalle für wiederkehrende Ausgaben.</summary>
public static class RepeatInterval
{
    public const string Weekly = "weekly";
    public const string Monthly = "monthly";
    public const string Yearly = "yearly";

    public static readonly IReadOnlyList<string> All = [Weekly, Monthly, Yearly];

    public static string Label(string interval) => interval switch
    {
        Weekly => "Wöchentlich",
        Yearly => "Jährlich",
        _ => "Monatlich"
    };

    /// <summary>
    /// Nächster Termin. Monatlich/jährlich wird der Ankertag beibehalten (31.01. → 28.02. → 31.03.).
    /// Gleiche Regel wie die Datenbankfunktion split_next_occurrence.
    /// </summary>
    public static DateTime Next(DateTime date, string interval, int? anchorDay = null)
    {
        if (interval == Weekly)
            return date.AddDays(7);

        var month = new DateTime(date.Year, date.Month, 1).AddMonths(interval == Yearly ? 12 : 1);
        var day = Math.Min(anchorDay ?? date.Day, DateTime.DaysInMonth(month.Year, month.Month));
        return month.AddDays(day - 1);
    }

    /// <summary>Erster Termin am oder nach <paramref name="from"/>, ausgehend vom bisherigen Termin.</summary>
    public static DateTime NextOnOrAfter(DateTime date, string interval, int? anchorDay, DateTime from)
    {
        while (date < from)
            date = Next(date, interval, anchorDay);
        return date;
    }
}
