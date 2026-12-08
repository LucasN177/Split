using Supabase.Postgrest;
using Supabase.Postgrest.Interfaces;
using Supabase.Postgrest.Models;

namespace Split.Infrastructure;

/// <summary>Hilfen für Abfragen, die mehr Zeilen liefern können als die Server-Grenze (Supabase: standardmäßig 1000).</summary>
internal static class QueryHelpers
{
    public const int PageSize = 1000;

    /// <summary>Für IN-Filter: so viele IDs passen sicher in eine URL.</summary>
    public const int IdChunkSize = 100;

    public static readonly QueryOptions ReturnRepresentation = new() { Returning = QueryOptions.ReturnType.Representation };

    /// <summary>
    /// Lädt alle Seiten einer Abfrage. Die Abfrage muss eine eindeutige Sortierung haben.
    /// Es wird so lange weitergeladen, bis eine leere Seite kommt – so funktioniert es auch,
    /// wenn der Server weniger Zeilen pro Anfrage liefert als angefordert.
    /// </summary>
    public static async Task<List<T>> GetAll<T>(Func<IPostgrestTable<T>> query) where T : BaseModel, new()
    {
        var all = new List<T>();
        while (true)
        {
            var page = await query().Range(all.Count, all.Count + PageSize - 1).Get();
            if (page.Models.Count == 0)
                return all;
            all.AddRange(page.Models);
        }
    }

    /// <summary>Lädt Datensätze für viele IDs in Blöcken (IN-Filter) und mit Paging.</summary>
    public static async Task<List<T>> GetAllByIds<T>(IReadOnlyCollection<string> ids, Func<List<string>, IPostgrestTable<T>> query)
        where T : BaseModel, new()
    {
        var all = new List<T>();
        foreach (var chunk in ids.Distinct().Chunk(IdChunkSize))
        {
            var list = chunk.ToList();
            all.AddRange(await GetAll(() => query(list)));
        }
        return all;
    }

    /// <summary>
    /// Löscht einen Datensatz und prüft, ob tatsächlich etwas gelöscht wurde.
    /// RLS filtert verbotene Zeilen still heraus – ohne diese Prüfung würde "Erfolg" gemeldet.
    /// </summary>
    public static async Task<bool> DeleteChecked<T>(Supabase.Client client, T model) where T : BaseModel, new()
    {
        var result = await client.From<T>().Delete(model, ReturnRepresentation);
        return result.Models.Count > 0;
    }
}
