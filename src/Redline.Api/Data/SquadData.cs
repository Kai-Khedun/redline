using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Redline.Analytics;
using Redline.Analytics.Readiness;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Data;

/// <summary>
/// The squad's stored data, loaded once into memory (a few thousand rows) and analysed on read by Redline.Analytics.
/// Derived values are never stored: they are computed here and memoised per athlete and day (brief §6).
/// </summary>
public sealed class SquadData
{
    private readonly ConcurrentDictionary<(int AthleteId, DateOnly Day), AthleteDaySnapshot> _snapshots = new();
    private Func<Session, double?>? _sessionMedianRpe;
    private ILookup<int, SessionParticipation>? _participations;
    private ILookup<int, WellnessEntry>? _wellness;
    private ILookup<int, HrvReading>? _hrv;
    private ILookup<int, CmjTest>? _cmj;

    public required SeedRun SeedRun { get; init; }
    public required Club Club { get; init; }
    public required Squad Squad { get; init; }
    public required List<Athlete> Athletes { get; init; }
    public required List<Session> Sessions { get; init; }
    public required List<SessionParticipation> Participations { get; init; }
    public required List<GpsSummary> Gps { get; init; }
    public required List<WellnessEntry> Wellness { get; init; }
    public required List<HrvReading> Hrv { get; init; }
    public required List<CmjTest> Cmj { get; init; }
    public required List<BaselineTest> BaselineTests { get; init; }
    public required List<ConsentRecord> Consents { get; init; }
    public required List<Injury> Injuries { get; init; }
    public required List<RtpCase> RtpCases { get; init; }
    public required List<RtpCriterion> RtpCriteria { get; init; }
    public required List<GrowthMeasurement> Growth { get; init; }
    public required List<PlannedSession> Planned { get; init; }
    public required List<Device> Devices { get; init; }
    public required AnalyticsConfig Config { get; init; }

    /// <summary>The demo's "today" (server clock): the last day with data. Clients never choose it.</summary>
    public DateOnly Today => SeedRun.AsOfDate;

    /// <summary>
    /// The day consent is checked on: request time. That is the later of the demo's today and the real date
    /// the data was loaded, so a consent change made now takes effect at once (the cache is dropped on every change).
    /// </summary>
    public required DateOnly ConsentDay { get; init; }

    public Athlete? Find(int athleteId) => Athletes.FirstOrDefault(a => a.Id == athleteId);

    /// <summary>Engine input for an athlete on a day; consent is always evaluated on <see cref="Today"/>.</summary>
    public AthleteAnalyticsInput InputFor(Athlete athlete, DateOnly asOf)
    {
        _sessionMedianRpe ??= AnalyticsInputMapper.SessionMedianRpeLookup(Participations, Consents, ConsentDay);
        return AnalyticsInputMapper.ForAthlete(
            athlete,
            // Grouped by athlete once: these are the long lists, and every analysis needs one athlete's part of them.
            (_participations ??= Participations.ToLookup(p => p.AthleteId))[athlete.Id],
            (_wellness ??= Wellness.ToLookup(w => w.AthleteId))[athlete.Id],
            (_hrv ??= Hrv.ToLookup(h => h.AthleteId))[athlete.Id],
            (_cmj ??= Cmj.ToLookup(c => c.AthleteId))[athlete.Id],
            BaselineTests.Where(b => b.AthleteId == athlete.Id),
            Consents.Where(c => c.AthleteId == athlete.Id),
            asOf,
            consentCheckedOn: ConsentDay,
            _sessionMedianRpe);
    }

    /// <summary>The engine's analysis of one athlete on one day (memoised).</summary>
    public AthleteDaySnapshot Analyse(Athlete athlete, DateOnly asOf) =>
        _snapshots.GetOrAdd((athlete.Id, asOf), key => AthleteDay.Analyse(InputFor(athlete, key.Day), key.Day, Config));

    /// <summary>Days the weekly report looks back over.</summary>
    private const int ReportDays = 7;

    /// <summary>Analyses everyone for today and the week the report covers, so the first page to ask doesn't have to.</summary>
    public void Prepare()
    {
        foreach (var athlete in Athletes)
        {
            for (int daysAgo = 0; daysAgo < ReportDays; daysAgo++)
            {
                Analyse(athlete, Today.AddDays(-daysAgo));
            }
        }
    }

    public bool HasConsent(Athlete athlete, ConsentType type) =>
        AnalyticsInputMapper.HasConsent(Consents.Where(c => c.AthleteId == athlete.Id), type, ConsentDay, athlete.IsMinorOn(ConsentDay));

    /// <summary>
    /// Whether they agreed to be watched live: a "yes" to GPS data given on a text that says so. An older "yes" was about
    /// session totals only, so it doesn't count until they have read the new text and saved again.
    /// </summary>
    public bool AgreedToLiveTracking(Athlete athlete) =>
        HasConsent(athlete, ConsentType.GpsPerformance)
        && AnalyticsInputMapper.LatestDecision(Consents.Where(c => c.AthleteId == athlete.Id), ConsentType.GpsPerformance, ConsentDay) is { } given
        && TextsAboutLiveTracking.Contains(given.Version);

    /// <summary>Versions of the privacy text that explain live trackers. Add each new version that still does.</summary>
    private static readonly string[] TextsAboutLiveTracking = ["2026.3"];

    public static async Task<SquadData> LoadAsync(RedlineDbContext db, CancellationToken ct)
    {
        var seedRun = await db.SeedRuns.AsNoTracking().OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("The database has not been seeded. Run the seeder first.");
        var squad = await db.Squads.AsNoTracking().Include(s => s.Club).OrderBy(s => s.Id).FirstAsync(ct);
        var athletes = await db.Athletes.AsNoTracking().OrderBy(a => a.ShirtNumber).ToListAsync(ct);
        var sessions = await db.Sessions.AsNoTracking().ToListAsync(ct);
        var participations = await db.SessionParticipations.AsNoTracking().ToListAsync(ct);
        var gps = await db.GpsSummaries.AsNoTracking().ToListAsync(ct);
        var wellness = await db.WellnessEntries.AsNoTracking().ToListAsync(ct);
        var hrv = await db.HrvReadings.AsNoTracking().ToListAsync(ct);
        var cmj = await db.CmjTests.AsNoTracking().ToListAsync(ct);
        var baselines = await db.BaselineTests.AsNoTracking().ToListAsync(ct);
        var consents = await db.ConsentRecords.AsNoTracking().ToListAsync(ct);
        var injuries = await db.Injuries.AsNoTracking().ToListAsync(ct);
        var rtpCases = await db.RtpCases.AsNoTracking().ToListAsync(ct);
        var criteria = await db.RtpCriteria.AsNoTracking().ToListAsync(ct);
        var growth = await db.GrowthMeasurements.AsNoTracking().ToListAsync(ct);
        var planned = await db.PlannedSessions.AsNoTracking().ToListAsync(ct);
        var devices = await db.Devices.AsNoTracking().ToListAsync(ct);
        var thresholds = await db.ThresholdConfigs.AsNoTracking().Where(t => t.SquadId == squad.Id).ToListAsync(ct);

        // Wire navigation properties by id (untracked queries don't do it for us).
        var athletesById = athletes.ToDictionary(a => a.Id);
        var sessionsById = sessions.ToDictionary(s => s.Id);
        foreach (var p in participations) { p.Session = sessionsById[p.SessionId]; p.Athlete = athletesById[p.AthleteId]; }
        foreach (var g in gps) { g.Session = sessionsById[g.SessionId]; g.Athlete = athletesById[g.AthleteId]; }
        foreach (var w in wellness) { w.Athlete = athletesById[w.AthleteId]; }
        foreach (var h in hrv) { h.Athlete = athletesById[h.AthleteId]; }
        foreach (var c in cmj) { c.Athlete = athletesById[c.AthleteId]; }
        foreach (var b in baselines) { b.Athlete = athletesById[b.AthleteId]; }
        foreach (var c in consents) { c.Athlete = athletesById[c.AthleteId]; }
        foreach (var i in injuries) { i.Athlete = athletesById[i.AthleteId]; }
        var injuriesById = injuries.ToDictionary(i => i.Id);
        foreach (var r in rtpCases) { r.Injury = injuriesById[r.InjuryId]; injuriesById[r.InjuryId].RtpCase = r; }
        var casesById = rtpCases.ToDictionary(r => r.Id);
        foreach (var c in criteria) { c.RtpCase = casesById[c.RtpCaseId]; }
        foreach (var g in growth) { g.Athlete = athletesById[g.AthleteId]; }

        // Unknown keys (e.g. from an older seed) are ignored rather than taking the API down.
        var known = AnalyticsDefaults.All.Select(d => d.Key).ToHashSet();
        var config = AnalyticsConfig.FromOverrides(thresholds.Where(t => known.Contains(t.Key)).ToDictionary(t => t.Key, t => t.Value));

        return new SquadData
        {
            ConsentDay = seedRun.AsOfDate > DateOnly.FromDateTime(DateTime.UtcNow) ? seedRun.AsOfDate : DateOnly.FromDateTime(DateTime.UtcNow),
            SeedRun = seedRun, Club = squad.Club, Squad = squad, Athletes = athletes, Sessions = sessions,
            Participations = participations, Gps = gps, Wellness = wellness, Hrv = hrv, Cmj = cmj, BaselineTests = baselines,
            Consents = consents, Injuries = injuries, RtpCases = rtpCases, RtpCriteria = criteria, Growth = growth,
            Planned = planned, Devices = devices, Config = config,
        };
    }
}

/// <summary>
/// The loaded <see cref="SquadData"/>, shared by every request. Every change made through the app drops it at once
/// (<see cref="Invalidate"/>); the lifetime is only there to notice a reseed from outside.
/// </summary>
public sealed class SquadDataCache(IServiceScopeFactory scopes, ILogger<SquadDataCache> log)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly LoadedCopy<SquadData> _copy = new(async (inBackground, ct) =>
        {
            using var scope = scopes.CreateScope();
            var data = await SquadData.LoadAsync(scope.ServiceProvider.GetRequiredService<RedlineDbContext>(), ct);
            if (inBackground)
            {
                data.Prepare(); // nobody is waiting, so do the slow part now
            }
            return data;
        },
        Lifetime, grace: Lifetime, TimeProvider.System,
        ex => log.LogWarning(ex, "Could not refresh the squad's data; the last copy stays in use a little longer."));

    public Task<SquadData> GetAsync(CancellationToken ct) => _copy.GetAsync(ct);

    /// <summary>Loads and analyses everyone before the first visitor asks. Someone who asks meanwhile gets the data as soon as it is read.</summary>
    public async Task WarmUpAsync(CancellationToken ct) => (await GetAsync(ct)).Prepare();

    /// <summary>Drop the data (after a write, or when tests reseed). Nobody who asks after this gets what was read before it.</summary>
    public void Invalidate() => _copy.Invalidate();
}
