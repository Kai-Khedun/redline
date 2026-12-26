using Redline.Analytics;
using Redline.Analytics.Explain;
using Redline.Analytics.Planning;
using Redline.Analytics.Load;
using Redline.Analytics.Readiness;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Domain;

namespace Redline.Api.Views;

/// <summary>The Squad Command Centre (brief §4.1): constellation, KPI strip, Today's Brief and the microcycle strip.</summary>
public static class SquadOverview
{
    public static SquadOverviewDto Build(SquadData data, CurrentUser user)
    {
        DateOnly today = data.Today;
        var rows = data.Athletes.Select(a => (Athlete: a, Day: data.Analyse(a, today))).ToList();

        double maxAcute = rows.Max(r => AcuteDaily(r.Day));
        var players = rows.Select(r => new ConstellationPlayerDto(
            r.Athlete.Id, r.Athlete.FirstName, r.Athlete.LastName, r.Athlete.ShirtNumber,
            r.Athlete.Position.ToString(), r.Athlete.PositionLabel,
            DisplayStatus(r.Athlete, r.Day.Readiness), RawStatus(r.Athlete, r.Day.Readiness), r.Athlete.Status.ToString(),
            // Index only for roles with health detail, and never for an unavailable player (see RoleText.Index).
            user.CanReadHealthDetail(r.Athlete.Id) && r.Athlete.Status != AvailabilityStatus.Unavailable ? r.Day.Readiness.Index?.Index : null,
            maxAcute > 0 ? Math.Round(AcuteDaily(r.Day) / maxAcute, 3) : 0,
            [.. r.Day.Readiness.LoadFlags.Select(f => f.Kind.ToString())],
            r.Athlete.IsMinorOn(today))).ToList();

        return new SquadOverviewDto(today, Kpis(data, rows, user), players, TodaysBrief.Build(data, rows, user), Microcycle(data));
    }

    /// <summary>Availability outranks readiness on the orb: an injured player is "Unavailable", never "Ready".</summary>
    public static string DisplayStatus(Athlete athlete, ReadinessResult readiness) =>
        athlete.Status == AvailabilityStatus.Unavailable ? "Unavailable" : readiness.Status.ToString();

    /// <summary>
    /// The readiness status in the JSON: "NotAssessed" for an unavailable player, so no client can read an injured player as
    /// "Ready". Readiness is about training today, and an unavailable player isn't training with the squad.
    /// </summary>
    public static string RawStatus(Athlete athlete, ReadinessResult readiness) =>
        athlete.Status == AvailabilityStatus.Unavailable ? "NotAssessed" : readiness.Status.ToString();

    /// <summary>Acute load for the ring: EWMA acute when available, else the mean of the last 7 days.</summary>
    private static double AcuteDaily(AthleteDaySnapshot day) =>
        day.Load.AcwrEwma.AcuteAu ?? (day.Load.Daily.Count > 0 ? day.Load.Daily.TakeLast(7).Average(d => d.LoadAu) : 0);

    private static KpiDto Kpis(SquadData data, List<(Athlete Athlete, AthleteDaySnapshot Day)> rows, CurrentUser user)
    {
        DateOnly today = data.Today;
        int available = rows.Count(r => r.Athlete.Status == AvailabilityStatus.Available);
        var withEwma = rows.Where(r => r.Day.Load.AcwrEwma.Availability == MetricAvailability.Available).ToList();
        double? acute = withEwma.Count > 0 ? withEwma.Average(r => r.Day.Load.AcwrEwma.AcuteAu!.Value) : null;
        double? chronic = withEwma.Count > 0 ? withEwma.Average(r => r.Day.Load.AcwrEwma.ChronicAu!.Value) : null;

        var expected = rows.Where(r => data.HasConsent(r.Athlete, ConsentType.HrvWellness)).Select(r => r.Athlete.Id).ToHashSet();
        int checkIns = data.Wellness.Count(w => w.Date == today && expected.Contains(w.AthleteId));
        bool fullCounts = user.Role != UserRole.Coach;
        var nextMatch = data.Planned.Where(p => p.TemplateKey == "match" && p.Date > today).OrderBy(p => p.Date).FirstOrDefault();

        return new KpiDto(
            available, rows.Count, Math.Round(available * 100.0 / rows.Count, 1),
            // Flag and caution counts are for players who are available to train (same rule as the orb).
            rows.Count(r => r.Athlete.Status != AvailabilityStatus.Unavailable && r.Day.Readiness.Status == ReadinessStatus.Flag),
            rows.Count(r => r.Athlete.Status != AvailabilityStatus.Unavailable && r.Day.Readiness.Status == ReadinessStatus.Caution),
            acute is null ? null : Math.Round(acute.Value, 1),
            chronic is null ? null : Math.Round(chronic.Value, 1),
            acute is not null && chronic is > 0 ? Math.Round(acute.Value / chronic.Value, 2) : null,
            // A coach gets no check-in figure: "22 of 24 expected", or even 91.7% (only 22/24 gives that in a squad of 25),
            // would tell them that one player has HRV & wellness consent off.
            fullCounts ? checkIns : null, fullCounts ? expected.Count : null,
            fullCounts ? (expected.Count == 0 ? 0 : Math.Round(checkIns * 100.0 / expected.Count, 1)) : null,
            nextMatch is null ? null : nextMatch.Date.DayNumber - today.DayNumber,
            PlainWords.SquadTraining(acute is not null && chronic is > 0 ? acute / chronic : null, data.Config));
    }

    /// <summary>Three days back (actual squad mean sRPE) and three ahead (planned template load) around today.</summary>
    private static List<MicrocycleDayDto> Microcycle(SquadData data)
    {
        var days = new List<MicrocycleDayDto>();
        for (int offset = -3; offset <= 3; offset++)
        {
            DateOnly date = data.Today.AddDays(offset);
            if (offset <= 0)
            {
                var sessions = data.Sessions.Where(s => s.Date == date && s.MatchDayCode is not null).ToList();
                var main = sessions.FirstOrDefault(s => s.Type == SessionType.Match) ?? sessions.FirstOrDefault();
                var perAthlete = data.Participations
                    .Where(p => p.Session.Date == date && p.Session.MatchDayCode is not null && p.SrpeLoad is not null)
                    .GroupBy(p => p.AthleteId)
                    .Select(g => (double)g.Sum(p => p.SrpeLoad!.Value))
                    .ToList();
                days.Add(new MicrocycleDayDto(date, Code(main?.MatchDayCode ?? MatchDayCode.MDPlus2), main?.Title ?? "Off", "actual",
                    perAthlete.Count > 0 ? Math.Round(perAthlete.Average()) : 0, offset == 0, null));
            }
            else
            {
                var plan = data.Planned.FirstOrDefault(p => p.Date == date && p.AthleteId is null);
                days.Add(new MicrocycleDayDto(date, PlannedCode(plan?.TemplateKey), PlannedLabel(plan?.TemplateKey), "planned", plan?.ExpectedSrpe, false,
                    PlainWords.Effort(PlannerTemplates.All.FirstOrDefault(t => t.Key == plan?.TemplateKey)?.Rpe ?? 0)));
            }
        }
        return days;
    }

    public static string Code(MatchDayCode code) => code switch
    {
        MatchDayCode.MDMinus4 => "MD-4",
        MatchDayCode.MDMinus3 => "MD-3",
        MatchDayCode.MDMinus2 => "MD-2",
        MatchDayCode.MDMinus1 => "MD-1",
        MatchDayCode.MD => "MD",
        MatchDayCode.MDPlus1 => "MD+1",
        _ => "MD+2",
    };

    private static string PlannedCode(string? key) => key switch
    {
        "md-4-strength-ssg" => "MD-4",
        "md-3-high-intensity" => "MD-3",
        "md-2-tactical" => "MD-2",
        "md-1-activation" => "MD-1",
        "match" => "MD",
        "md+1-recovery" or "md+1-top-up" => "MD+1",
        _ => "MD+2",
    };

    private static string PlannedLabel(string? key) => key switch
    {
        "md-4-strength-ssg" => "Strength / small-sided",
        "md-3-high-intensity" => "High-intensity",
        "md-2-tactical" => "Tactical",
        "md-1-activation" => "Activation",
        "match" => "Match",
        "md+1-recovery" => "Recovery",
        "md+1-top-up" => "Top-up",
        _ => "Off",
    };
}

/// <summary>
/// Today's Brief: deterministic templates over the engine's flags (no LLM), sorted by severity, worded for the caller's role.
/// It names what was measured or self-reported and never infers why (brief §14.7).
/// </summary>
public static class TodaysBrief
{
    public static TodaysBriefDto Build(SquadData data, List<(Athlete Athlete, AthleteDaySnapshot Day)> rows, CurrentUser user)
    {
        var items = new List<BriefItemDto>();

        foreach (var (athlete, day) in rows.Where(r => r.Athlete.Status != AvailabilityStatus.Unavailable)
                     .OrderBy(r => r.Day.Readiness.Index?.Index ?? 100m))
        {
            var readiness = day.Readiness;
            bool full = user.CanReadHealthDetail(athlete.Id);
            var reasons = RoleText.Reasons(readiness, full).ToList();
            var plain = RoleText.PlainReasons(day);
            if (readiness.Status == ReadinessStatus.Flag)
            {
                if (readiness.LoadFlags.Count == 0 && day.Load.AcwrEwma.Band == AcwrBand.Typical)
                {
                    reasons.Add("load in the typical range");
                    plain.Add("Training load looks ordinary");
                }
                items.Add(new BriefItemDto(athlete.Id, athlete.FullName, "needs-a-look", "flag", $"{athlete.FullName}: {Join(reasons)}.", plain,
                    UsualLines.WhyFlagged(data, athlete, user)));
            }
            else if (readiness.Status == ReadinessStatus.Caution || readiness.LoadFlags.Count > 0)
            {
                string severity = readiness.Status == ReadinessStatus.Caution ? "caution" : "load";
                items.Add(new BriefItemDto(athlete.Id, athlete.FullName, "keep-an-eye-on", severity, $"{athlete.FullName}: {Join(reasons)}.", plain));
            }
        }

        foreach (var athlete in data.Athletes.Where(a => a.Status != AvailabilityStatus.Available))
        {
            items.Add(new BriefItemDto(athlete.Id, athlete.FullName, "availability", "availability", $"{athlete.FullName}: {AvailabilityText(data, athlete, user)}.",
                [AvailabilityText(data, athlete, user) is { Length: > 0 } t ? char.ToUpperInvariant(t[0]) + t[1..] : ""]));
        }

        int needs = items.Count(i => i.Section == "needs-a-look");
        int watch = items.Count(i => i.Section == "keep-an-eye-on");
        string headline = needs == 0 && watch == 0
            ? "No readiness flags today."
            : $"{Plural(needs, "player needs", "players need")} a look; {Plural(watch, "other to keep an eye on", "others to keep an eye on")}.";
        return new TodaysBriefDto(headline, items);
    }

    /// <summary>
    /// What availability means today, worded from the RTP stage for medical roles (return to sport = full training, not
    /// yet match-fit) and from availability alone for everyone else (no clinical detail such as "rehab").
    /// </summary>
    public static string AvailabilityText(SquadData data, Athlete athlete, CurrentUser user)
    {
        var rtp = data.Injuries.Where(i => i.AthleteId == athlete.Id && i.ReturnedOn is null).Select(i => i.RtpCase).FirstOrDefault(r => r is not null);
        if (rtp is null || !user.CanReadMedical(athlete.Id))
        {
            return athlete.Status == AvailabilityStatus.Unavailable ? "unavailable" : "limited availability (training, not selected)";
        }
        string what = rtp.Stage switch
        {
            RtpStage.ReturnToSport => "full training, not yet match-fit",
            RtpStage.ReturnToParticipation => "modified training",
            _ => "unavailable",
        };
        return $"{what} ({Stage(rtp.Stage)} since {rtp.StageEnteredOn:d MMM})";
    }

    public static string Stage(RtpStage stage) => stage switch
    {
        RtpStage.Injured => "injured",
        RtpStage.RehabControl => "rehab",
        RtpStage.ReturnToParticipation => "return to participation",
        RtpStage.ReturnToSport => "return to sport",
        _ => "return to performance",
    };

    private static string Join(IReadOnlyList<string> parts) => string.Join("; ", parts);

    private static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
