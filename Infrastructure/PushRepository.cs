using Split.Core.Interfaces.Infrastructure;
using Split.Core.Interfaces.Response;
using Split.Core.Models;
using Split.Core.Models.Database;

namespace Split.Infrastructure;

public class PushRepository(Supabase.Client client) : IPushRepository
{
    public async Task<IResponse> SaveSubscription(PushSubscriptionDto subscription)
    {
        try
        {
            // RPC statt Upsert: Ein Gerät, das vorher ein anderer Benutzer abonniert hatte,
            // gehört danach dem aktuellen Benutzer (ein Upsert würde an RLS scheitern).
            await client.Rpc("split_save_push_subscription", new Dictionary<string, object>
            {
                ["p_endpoint"] = subscription.Endpoint,
                ["p_p256dh"] = subscription.P256dh,
                ["p_auth"] = subscription.Auth
            });
            return Response.Success();
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }

    public async Task<IResponse> DeleteSubscription(string endpoint)
    {
        try
        {
            await client.From<PushSubscriptionDto>().Where(x => x.Endpoint == endpoint).Delete();
            return Response.Success();
        }
        catch (Exception ex)
        {
            return Response.Failure(ex.Message, ex);
        }
    }
}
