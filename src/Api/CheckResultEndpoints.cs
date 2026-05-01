using TunnelCanary.Models;

namespace TunnelCanary.Api;

public static class CheckResultEndpoints
{
    public static void MapCheckResultApi(this WebApplication app)
    {
        app.MapGet("/api/results/latest", (Status status) =>
        {
            var r = status.LastResult;
            if (r == null)
            {
                return Results.NotFound();
            }

            return Results.Ok(new
            {
                r.Id,
                r.Timestamp,
                r.Success,
                r.Findings,
                r.RawStatusJson,
                r.Error,
                r.ConnectedPeerCount,
                r.TotalPeerCount,
                r.DiscoveryServiceConnected,
                r.NotificationSent
            });
        });
    }
}
