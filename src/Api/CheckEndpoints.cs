using TunnelCanary.Data;
using TunnelCanary.Models;
using TunnelCanary.Workers;

namespace TunnelCanary.Api;

public static class CheckEndpoints
{
    public static void MapCheckApi(this WebApplication app)
    {
        app.MapGet("/api/config/excluded", (JsonStateStore store) =>
            Results.Ok(store.State.ExcludedSystemIds));

        app.MapPut("/api/config/excluded", async (List<string> excludedSystemIds, JsonStateStore store, CheckSchedulerService scheduler) =>
        {
            await store.MutateAsync(state => state.ExcludedSystemIds = excludedSystemIds);
            scheduler.Kick();
            return Results.Ok(excludedSystemIds);
        });

        app.MapPost("/api/check", (CheckSchedulerService scheduler, Status status) =>
        {
            scheduler.Kick();
            return Results.Accepted(null, new { checkCount = status.CheckCount });
        });
    }
}
