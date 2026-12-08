using Split.Core.Interfaces.Infrastructure;
using Split.Core.Interfaces.Response;
using Split.Core.Models;
using FileOptions = Supabase.Storage.FileOptions;

namespace Split.Infrastructure;

/// <summary>Belegfotos im privaten Storage-Bucket "split-receipts" (Pfad "&lt;group_id&gt;/&lt;datei&gt;").</summary>
public class ReceiptRepository(Supabase.Client client) : IReceiptRepository
{
    private const string Bucket = "split-receipts";

    public async Task<IResponse<string>> Upload(string groupId, byte[] content, string fileName, string contentType)
    {
        try
        {
            var extension = Path.GetExtension(fileName).ToLowerInvariant();
            var path = $"{groupId}/{Guid.NewGuid():N}{extension}";
            await client.Storage.From(Bucket).Upload(content, path, new FileOptions { ContentType = contentType, Upsert = false });
            return Response<string>.Success(path);
        }
        catch (Exception ex)
        {
            return Response<string>.Failure(ex);
        }
    }

    public async Task<IResponse<string>> GetUrl(string path)
    {
        try
        {
            var url = await client.Storage.From(Bucket).CreateSignedUrl(path, 3600);
            return Response<string>.Success(url);
        }
        catch (Exception ex)
        {
            return Response<string>.Failure(ex);
        }
    }

    public async Task<IResponse> Delete(string path)
    {
        try
        {
            await client.Storage.From(Bucket).Remove(path);
            return Response.Success();
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse> DeleteGroupFolder(string groupId)
    {
        try
        {
            var bucket = client.Storage.From(Bucket);
            // Nach jedem Löschen wieder von vorne lesen, bis der Ordner leer ist (begrenzt, falls nichts gelöscht wird)
            for (var round = 0; round < 100; round++)
            {
                var files = await bucket.List(groupId, new Supabase.Storage.SearchOptions { Limit = 100, Offset = 0 });
                var paths = files?.Where(f => !string.IsNullOrEmpty(f.Name) && f.Id is not null)
                    .Select(f => $"{groupId}/{f.Name}")
                    .ToList() ?? [];
                if (paths.Count == 0)
                    return Response.Success();

                var removed = await bucket.Remove(paths);
                if ((removed?.Count ?? 0) < paths.Count)
                    return Response.Failure("Nicht alle Belege konnten gelöscht werden (keine Berechtigung?).", null);
            }
            return Response.Failure("Zu viele Belege – bitte erneut versuchen.", null);
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }
}
