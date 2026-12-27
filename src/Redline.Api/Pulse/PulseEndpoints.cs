using Microsoft.AspNetCore.Http.HttpResults;
using Redline.Analytics;
using Redline.Api.Contracts;
using Redline.Api.Auth;
using Redline.Infrastructure.Tracking;

namespace Redline.Api.Pulse;

/// <summary>REST side of The Pulse: list replays, a replay's manifest, the post-session summary and heatmaps.</summary>
public static class PulseEndpoints
{
    /// <summary>Heatmap cell size (m): 5 m squares give a 21 × 14 grid on a 105 × 68 m pitch.</summary>
    private const double HeatmapCellM = 5;

    /// <summary>Summary m/min is left out under a minute of tracked time (too little to mean anything).</summary>
    private const double MinTrackedMinutesForRate = 1;

    public static void MapPulseApi(this IEndpointRouteBuilder app)
    {
        var pulse = app.MapGroup("/api/pulse").WithTags("Pulse").AddEndpointFilter<CurrentUserFilter>().ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest);
        pulse.MapGet("/", List);
        pulse.MapGet("/{sessionId:int}", GetManifest);
        pulse.MapGet("/{sessionId:int}/summary", GetSummary);
        pulse.MapGet("/{sessionId:int}/heatmap/{objectId:int}", GetHeatmap);
        pulse.ProducesProblem(StatusCodes.Status404NotFound);
        app.MapHub<PulseHub>(PulseHub.Path).RequireAuthorization(); // no valid token: the handshake gets a 401
    }

    private static async Task<Results<Ok<List<PulseReplayDto>>, ProblemHttpResult>> List(HttpContext http, ReplayLibrary library, CancellationToken ct)
    {
        if (Denied(http) is { } denied)
        {
            return denied;
        }
        var root = library.Root;
        var replays = new List<PulseReplayDto>();
        foreach (var row in await library.ListAsync(ct))
        {
            string? folder = root is null ? null : Path.Combine(root, row.FilePath);
            if (folder is null || !File.Exists(Path.Combine(folder, TrackingStore.ManifestFile)))
            {
                continue;
            }
            var manifest = TrackingStore.ReadManifest(folder);
            replays.Add(new PulseReplayDto(row.SessionId, row.Session.Title, row.Source.ToString(), row.Session.Date, manifest.HomeTeamName, manifest.AwayTeamName));
        }
        return TypedResults.Ok(replays);
    }

    private static async Task<Results<Ok<PulseManifestDto>, ProblemHttpResult>> GetManifest(
        int sessionId, HttpContext http, ReplayLibrary library, CancellationToken ct)
    {
        if (Denied(http) is { } denied)
        {
            return denied;
        }
        if (await library.GetAsync(sessionId, ct) is not { } d)
        {
            return NoReplay(sessionId);
        }
        var m = d.Manifest;
        var c = d.Config;
        int periodStart = 0;
        var periods = new List<PulsePeriodDto>();
        foreach (var p in m.Periods.OrderBy(p => p.Period))
        {
            int length = p.EndFrame - p.StartFrame + 1;
            periods.Add(new PulsePeriodDto(p.Period, periodStart, periodStart + length - 1, p.StartClockS));
            periodStart += length;
        }
        int lagSamples = (int)Math.Ceiling(Math.Max(c.HsrMinDwellS, c.SprintMinDwellS) * d.FrameRateHz - 1e-9);
        return TypedResults.Ok(new PulseManifestDto(
            d.SessionId,
            d.Title,
            $"Replay: open tracking data ({m.Source}), player names fictional",
            m.Credit,
            m.SourceDescription,
            m.HasDetectionFlags,
            d.FrameRateHz,
            d.FrameCount,
            m.PitchLengthM,
            m.PitchWidthM,
            m.HomeTeamName,
            m.AwayTeamName,
            periods,
            [.. d.Players.Where(p => p is not null).Select(p => new PulsePlayerDto(
                p.Info.ObjectId, p.Info.Team.ToString(), p.Info.ShirtNumber, p.Info.Role, p.Info.DisplayName, p.FirstIndex, p.LastIndex, Math.Round(p.DetectedShare, 3)))],
            [.. d.Coverage.Select(r => new PulseCoverageDto(r.Start, r.End))],
            Math.Round(d.Tracked.Count(t => t) / (double)d.FrameCount, 3),
            [.. d.Events.Select(e => new PulseEventDto(e.Index, e.Kind, e.Label))],
            [.. d.Moments.Select(x =>
            {
                int peak = x.Moment.PeakIndex;
                return new PulseMomentDto(x.Moment.Kind.ToString(), x.Player.Info.ObjectId, x.StartIndex, x.PeakIndex, x.EndIndex, Math.Round(d.ClockS[x.PeakIndex], 1),
                    Math.Round(x.Moment.FromMs, 2), Math.Round(x.Moment.ToMs, 2), Math.Round(x.Moment.DurationS, 1), Math.Round(x.Moment.DistanceM, 1),
                    Math.Round(x.Player.X[peak], 1), Math.Round(x.Player.Y[peak], 1), ReplayDataset.CurveReachS, x.SpeedCurveMs);
            })],
            new PulseThresholdsDto(AnalyticsDefaults.WalkMaxSpeedMs, AnalyticsDefaults.JogMaxSpeedMs, c.HsrThresholdMs, c.SprintThresholdMs, c.AccelThresholdMs2, c.DecelThresholdMs2,
                c.HsrMinDwellS, c.SprintMinDwellS, c.AccelMinDurationS, c.SmoothingWindowS, lagSamples / d.FrameRateHz)));
    }

    private static async Task<Results<Ok<PulseSummaryDto>, ProblemHttpResult>> GetSummary(
        int sessionId, HttpContext http, ReplayLibrary library, CancellationToken ct)
    {
        if (Denied(http) is { } denied)
        {
            return denied;
        }
        if (await library.GetAsync(sessionId, ct) is not { } d)
        {
            return NoReplay(sessionId);
        }
        var players = d.Players.Where(p => p is not null).Select(p =>
        {
            var s = p.Summary;
            return new PulsePlayerSummaryDto(
                p.Info.ObjectId,
                Math.Round(s.TotalDistanceM, 1),
                Math.Round(s.HsrDistanceM, 1),
                Math.Round(s.SprintDistanceM, 1),
                s.HsrEfforts,
                s.SprintEfforts,
                s.Accels,
                s.Decels,
                s.MaxSpeedMs is { } peak ? Math.Round(peak, 2) : null,
                Math.Round(s.EstimatedDistanceM, 1),
                Math.Round(s.TrackedMinutes, 1),
                s.TrackedMinutes >= MinTrackedMinutesForRate ? Math.Round(s.TotalDistanceM / s.TrackedMinutes, 1) : null,
                Math.Round(p.DetectedShare, 3),
                s.RejectedSamples,
                Math.Round(s.WalkDistanceM, 1),
                Math.Round(s.JogDistanceM, 1));
        }).ToList();
        return TypedResults.Ok(new PulseSummaryDto(sessionId, players));
    }

    private static async Task<Results<Ok<PulseHeatmapDto>, ProblemHttpResult>> GetHeatmap(
        int sessionId, int objectId, HttpContext http, ReplayLibrary library, CancellationToken ct)
    {
        if (Denied(http) is { } denied)
        {
            return denied;
        }
        if (await library.GetAsync(sessionId, ct) is not { } d)
        {
            return NoReplay(sessionId);
        }
        var player = objectId >= 1 && objectId <= d.Players.Length ? d.Players[objectId - 1] : null;
        if (player is null)
        {
            return TypedResults.Problem($"No player {objectId} in this replay.", statusCode: StatusCodes.Status404NotFound, title: "Unknown player");
        }
        int columns = (int)Math.Ceiling(d.Manifest.PitchLengthM / HeatmapCellM);
        int rows = (int)Math.Ceiling(d.Manifest.PitchWidthM / HeatmapCellM);
        var seconds = new double[columns * rows];
        double frameS = 1 / d.FrameRateHz, tracked = 0, detected = 0;
        for (int s = 0; s < player.State.Length; s++)
        {
            if (player.State[s] == PresenceState.Absent)
            {
                continue;
            }
            // Teams change ends at half-time: rotate the second half 180° so both halves face the way they did in the first.
            int sign = d.Period[player.FirstIndex + s] == 1 ? 1 : -1;
            int col = Math.Clamp((int)((sign * player.X[s] + d.Manifest.PitchLengthM / 2) / HeatmapCellM), 0, columns - 1);
            int row = Math.Clamp((int)((sign * player.Y[s] + d.Manifest.PitchWidthM / 2) / HeatmapCellM), 0, rows - 1);
            seconds[row * columns + col] += frameS;
            tracked += frameS;
            detected += player.State[s] == PresenceState.Detected ? frameS : 0;
        }
        return TypedResults.Ok(new PulseHeatmapDto(objectId, HeatmapCellM, columns, rows, [.. seconds.Select(v => Math.Round(v, 1))], Math.Round(tracked, 1), Math.Round(detected, 1)));
    }

    /// <summary>The Pulse is a squad view: staff only.</summary>
    private static ProblemHttpResult? Denied(HttpContext http) =>
        CurrentUserFilter.Current(http).CanReadSquad
            ? null
            : TypedResults.Problem("Athletes can only see their own data.", statusCode: StatusCodes.Status403Forbidden, title: "Not available for your role");

    private static ProblemHttpResult NoReplay(int sessionId) =>
        TypedResults.Problem($"There is no replay for session {sessionId}.", statusCode: StatusCodes.Status404NotFound, title: "No replay");
}
