using System.Security.Claims;
using Penzy.Api.Errors;

namespace Penzy.Api;

/// <summary>The routes in openapi.yaml. Each one hands over to PenzyService.</summary>
public static class Endpoints
{
    public static void MapPenzyEndpoints(this IEndpointRouteBuilder app)
    {
        // Liveness only: doesn't touch the database, so probes don't wake it from auto-pause.
        app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

        app.MapGet("/me", (PenzyService s, ClaimsPrincipal u) => s.GetMeAsync(Caller(u)));
        app.MapPatch("/me", (PenzyService s, ClaimsPrincipal u, UpdateMeRequest body) => s.UpdateMeAsync(Caller(u), body));
        app.MapGet("/me/sharing", (PenzyService s, ClaimsPrincipal u) => s.GetSharingAsync(Caller(u)));
        app.MapPut("/me/sharing", (PenzyService s, ClaimsPrincipal u, SharingBody body) => s.PutSharingAsync(Caller(u), body));

        app.MapGet("/roadmap", (PenzyService s, ClaimsPrincipal u) => s.GetRoadmapAsync(Caller(u)));
        app.MapPut("/roadmap/levels/{level:int}",
            (PenzyService s, ClaimsPrincipal u, int level, UpdateLevelRequest body) => s.UpdateLevelAsync(Caller(u), level, body));
        app.MapPost("/roadmap/levels/{level:int}/reopen",
            (PenzyService s, ClaimsPrincipal u, int level, ReopenRequest? body) => s.ReopenLevelAsync(Caller(u), level, body));

        app.MapGet("/today", (PenzyService s, ClaimsPrincipal u) => s.GetTodayAsync(Caller(u)));
        app.MapPost("/today/checkin", (PenzyService s, ClaimsPrincipal u) => s.CheckInAsync(Caller(u)));
        app.MapPost("/today/clean-day", (PenzyService s, ClaimsPrincipal u, CleanDayRequest body) => s.CleanDayAsync(Caller(u), body));
        app.MapPost("/today/goal-first", (PenzyService s, ClaimsPrincipal u, GoalFirstRequest body) => s.GoalFirstAsync(Caller(u), body));

        app.MapPost("/urges/parse", (ClaimsPrincipal u, ParseUrgeRequest body) =>
        {
            Caller(u); // signed-in users only, though nothing is stored
            return PenzyService.ParseUrge(body);
        });
        app.MapGet("/urges", (PenzyService s, ClaimsPrincipal u, string? status) => s.ListUrgesAsync(Caller(u), status));
        app.MapPost("/urges", async (PenzyService s, ClaimsPrincipal u, CreateUrgeRequest body) =>
        {
            var urge = await s.CreateUrgeAsync(Caller(u), body);
            return Results.Created($"/urges/{urge.Id}", urge);
        });
        app.MapPost("/urges/{id:guid}/decision",
            (PenzyService s, ClaimsPrincipal u, Guid id, UrgeDecisionRequest body) => s.DecideUrgeAsync(Caller(u), id, body));

        app.MapGet("/points", (PenzyService s, ClaimsPrincipal u) => s.GetPointsAsync(Caller(u)));

        app.MapGet("/circle/leaderboard", (PenzyService s, ClaimsPrincipal u, string? period) => s.GetLeaderboardAsync(Caller(u), period));
        app.MapGet("/circle/feed", (PenzyService s, ClaimsPrincipal u, int? limit) => s.GetFeedAsync(Caller(u), limit));
        app.MapGet("/circle/people/{userId:guid}", (PenzyService s, ClaimsPrincipal u, Guid userId) => s.GetProfileAsync(Caller(u), userId));
        app.MapDelete("/circle/people/{userId:guid}", async (PenzyService s, ClaimsPrincipal u, Guid userId) =>
        {
            await s.RemovePersonAsync(Caller(u), userId);
            return Results.NoContent();
        });
        app.MapPost("/circle/invites", async (PenzyService s, ClaimsPrincipal u) =>
            Results.Json(await s.CreateInviteAsync(Caller(u)), statusCode: StatusCodes.Status201Created));
        app.MapPost("/circle/invites/{code}/redeem",
            (PenzyService s, ClaimsPrincipal u, string code, RedeemRequest? body) => s.RedeemInviteAsync(Caller(u), code, body));
    }

    /// <summary>Who's calling: the token's object ID (Entra) or subject, and name.</summary>
    private static Caller Caller(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue("oid") ?? user.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(id))
            throw new ApiException(StatusCodes.Status401Unauthorized, "unauthorized", "The token has no user ID.");
        var name = user.FindFirstValue("name") ?? user.FindFirstValue("preferred_username") ?? "";
        return new Caller(id, name);
    }
}
