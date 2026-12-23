using Redline.Analytics;
using Redline.Analytics.Explain;
using Redline.Analytics.Growth;
using Redline.Analytics.Hrv;
using Redline.Analytics.Load;
using Redline.Analytics.Neuromuscular;
using Redline.Analytics.Readiness;
using Redline.Analytics.Wellness;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Api.Auth;
using Redline.Domain;

namespace Redline.Api.Views;

/// <summary>Player 360 (brief §4.2). Every view is computed on read from the engine; nothing derived is stored.</summary>
public static class AthleteViews
{
    public static AthleteCardDto Card(SquadData data, Athlete a)
    {
        var input = data.InputFor(a, data.Today);
        return new AthleteCardDto(a.Id, a.FirstName, a.LastName, a.ShirtNumber, a.Position.ToString(), a.PositionLabel,
            a.AgeOn(data.Today), a.IsMinorOn(data.Today), a.Status.ToString(), a.JoinedOn,
            data.Today.DayNumber - input.HistoryStart.DayNumber + 1);
    }

    public static AthleteSummaryDto Summary(SquadData data, Athlete a, CurrentUser user)
    {
        var day = data.Analyse(a, data.Today);
        bool full = user.CanReadHealthDetail(a.Id);
        var tabs = new TabAccessDto(
            Load: true,
            Wellness: user.CanReadHealthDetail(a.Id),
            Neuromuscular: true,
            Medical: user.CanReadMedical(a.Id),
            Growth: a.IsMinorOn(data.Today) && user.CanReadHealthDetail(a.Id));
        return new AthleteSummaryDto(
            data.Today, Card(data, a), SquadOverview.RawStatus(a, day.Readiness), SquadOverview.DisplayStatus(a, day.Readiness),
            RoleText.Reasons(day.Readiness, full),
            [.. day.Readiness.Domains.Select(d => RoleText.Domain(d, day.Cmj, full))],
            [.. day.Readiness.LoadFlags.Select(RoleText.Flag)],
            RoleText.Index(day.Readiness, full, unavailable: a.Status == AvailabilityStatus.Unavailable),
            tabs,
            a.Status == AvailabilityStatus.Available ? null : TodaysBrief.AvailabilityText(data, a, user),
            PlainVerdict(a, day.Readiness.Status, isSelf: user.Role == UserRole.Athlete));
    }

    /// <summary>
    /// The one line under a player's name. Availability comes first: after an injury the recent tests are the baseline, so
    /// "nothing is below normal" would be the wrong thing to say about someone who isn't back yet.
    /// </summary>
    private static string PlainVerdict(Athlete a, ReadinessStatus status, bool isSelf) => a.Status switch
    {
        AvailabilityStatus.Unavailable => isSelf ? "You're marked as unavailable right now" : $"{a.FirstName} isn't available right now",
        AvailabilityStatus.Modified => isSelf ? "You're training, but not fully available yet" : $"{a.FirstName} is training, but not fully available yet",
        _ => isSelf ? PlainWords.VerdictForPlayer(status) : PlainWords.Verdict(status, a.FirstName),
    };

    // ------------------------------------------------------------ Load

    public static LoadViewDto Load(SquadData data, Athlete a, DateOnly from, DateOnly to, bool fullDetail)
    {
        var config = data.Config;
        var today = data.Analyse(a, data.Today);
        var input = data.InputFor(a, data.Today);
        var daily = today.Load.Daily;
        var loads = daily.Select(d => d.LoadAu).ToList();
        var acute = Ewma.Series(loads, config.AcuteWindowDays);
        var chronic = Ewma.Series(loads, config.ChronicWindowDays);

        var days = new List<DailyLoadDto>();
        for (int i = 0; i < daily.Count; i++)
        {
            if (daily[i].Date < from || daily[i].Date > to)
            {
                continue;
            }
            var prefix = daily.Take(i + 1).ToList();
            var ewma = AcuteChronic.EwmaRatio(prefix, config);
            var uncoupled = AcuteChronic.UncoupledRolling(prefix, config);
            days.Add(new DailyLoadDto(daily[i].Date, daily[i].LoadAu, daily[i].ImputedSessions,
                Round(acute[i]), Round(chronic[i]), Round(ewma.Ratio, 3), Round(uncoupled.Ratio, 3)));
        }

        var weeks = new List<WeekDto>();
        for (int w = 0; w < 8; w++)
        {
            int end = daily.Count - 7 * w;
            if (end < 7)
            {
                break;
            }
            var mono = WeeklyLoad.MonotonyAndStrain(daily.Take(end).ToList());
            weeks.Add(new WeekDto(daily[end - 1].Date, mono.WeeklyLoadAu, mono.Availability.ToString(), Round(mono.Monotony, 2), Round(mono.StrainAu, 0)));
        }

        double? mss = data.BaselineTests.Where(b => b.AthleteId == a.Id && b.TestType == BaselineTestType.MaxSpeed && b.Value is not null)
            .OrderBy(b => b.TestedOn).LastOrDefault()?.Value;
        var minutes = data.Participations.Where(p => p.AthleteId == a.Id).ToDictionary(p => p.SessionId, p => p.DurationMin);
        var gps = !input.PerformanceConsented ? [] : data.Gps
            .Where(g => g.AthleteId == a.Id && g.Session.Date >= from && g.Session.Date <= to)
            .OrderByDescending(g => g.Session.Date)
            .Select(g => new GpsSessionDto(g.Session.Date, g.Session.Title, minutes.GetValueOrDefault(g.SessionId), g.TotalDistanceM,
                g.HsrDistanceM, g.SprintDistanceM, g.Accels, g.Decels, g.MaxSpeedMs, Math.Round(g.MaxSpeedMs * AnalyticsDefaults.KmhPerMs, 1),
                mss is > 0 ? Math.Round(g.MaxSpeedMs / mss.Value * 100, 1) : null, g.SampleRateHz, g.DataQuality.ToString()))
            .ToList();

        return new LoadViewDto(from, to,
            RoleText.Availability(today.Load.AcwrEwma.Availability == MetricAvailability.NotConsented ? MetricAvailability.NotConsented : MetricAvailability.Available, fullDetail),
            days, Acwr(today.Load.AcwrEwma, config, fullDetail), Acwr(today.Load.AcwrUncoupled, config, fullDetail),
            new WeekChangeDto(today.Load.WeekChange.Availability.ToString(), today.Load.WeekChange.ThisWeekAu, today.Load.WeekChange.PreviousWeekAu, Round(today.Load.WeekChange.ChangePct, 1)),
            weeks, Math.Round(today.Load.RpeCompliancePct, 1), today.Load.IsLowCompliance,
            [.. today.Load.Flags.Select(RoleText.Flag)], gps, input.PerformanceConsented ? mss : null);
    }

    /// <summary>The band edges and windows come from the squad's config, so the UI never hard-codes thresholds (rule 2).</summary>
    private static AcwrDto Acwr(AcwrResult r, AnalyticsConfig config, bool fullDetail)
    {
        bool ewma = r.Method == AcwrMethod.Ewma;
        return new AcwrDto(r.Method.ToString(), RoleText.Availability(r.Availability, fullDetail), Round(r.AcuteAu, 1), Round(r.ChronicAu, 1),
            Round(r.Ratio, 2), r.Band?.ToString(), r.History.Have, r.History.Need, r.History.Remaining,
            ewma ? config.AcwrTypicalRangeLow : null, ewma ? config.AcwrTypicalRangeHigh : null, ewma ? config.AcwrReviewThreshold : null,
            config.AcuteWindowDays, config.ChronicWindowDays, config.MonotonyHeuristicThreshold);
    }

    // ------------------------------------------------------------ Wellness and HRV (health detail: role-gated by the endpoint)

    public static WellnessViewDto Wellness(SquadData data, Athlete a, DateOnly from, DateOnly to)
    {
        var input = data.InputFor(a, data.Today);
        var today = WellnessScores.Compute(input.Wellness, data.Today, data.Config, input.WellnessAndHrvConsented);
        if (!input.WellnessAndHrvConsented)
        {
            return new WellnessViewDto(from, to, MetricAvailability.NotConsented.ToString(), 0, data.Config.WellnessMinBaselineEntries, []);
        }

        var byDate = input.Wellness.ToDictionary(w => w.Date);
        var days = new List<WellnessDayDto>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var result = WellnessScores.Compute(input.Wellness, date, data.Config, consented: true);
            byDate.TryGetValue(date, out var answer);
            var items = Enum.GetValues<WellnessItem>().Select(item => new WellnessItemDto(
                item.ToString(),
                answer?.Get(item),
                Round(result.Items.FirstOrDefault(i => i.Item == item)?.Z, 2))).ToList();
            days.Add(new WellnessDayDto(date, result.Availability.ToString(), Round(result.WellnessZ, 2), items));
        }
        return new WellnessViewDto(from, to, today.Availability.ToString(), today.Baseline.Have, today.Baseline.Need, days);
    }

    public static HrvViewDto Hrv(SquadData data, Athlete a, DateOnly from, DateOnly to)
    {
        var input = data.InputFor(a, data.Today);
        var today = HrvTrend.Compute(input.Hrv, data.Today, input.HistoryStart, data.Config, input.WellnessAndHrvConsented);
        if (!input.WellnessAndHrvConsented)
        {
            return new HrvViewDto(from, to, MetricAvailability.NotConsented.ToString(), false, [], null, null);
        }
        var byDate = input.Hrv.ToDictionary(h => h.Date);
        var days = new List<HrvDayDto>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var trend = HrvTrend.Compute(input.Hrv, date, input.HistoryStart, data.Config, consented: true);
            byDate.TryGetValue(date, out var reading);
            bool shown = trend.Availability == MetricAvailability.Available;
            days.Add(new HrvDayDto(date, Round(reading?.LnRmssd, 3), reading?.RestingHr,
                shown ? Round(trend.Rolling7, 3) : null, shown ? Round(trend.BandLower, 3) : null, shown ? Round(trend.BandUpper, 3) : null,
                shown ? trend.Position?.ToString() : null));
        }
        return new HrvViewDto(from, to, today.Availability.ToString(), today.IsProvisional, days, Round(today.RestingHr7, 1), Round(today.RestingHr60, 1));
    }

    // ------------------------------------------------------------ CMJ

    public static CmjViewDto Cmj(SquadData data, Athlete a, bool fullDetail)
    {
        var input = data.InputFor(a, data.Today);
        var today = CmjChange.Compute(input.Cmj, data.Today, data.Config, input.PerformanceConsented);
        if (!input.PerformanceConsented)
        {
            return new CmjViewDto(RoleText.Availability(MetricAvailability.NotConsented, fullDetail), 0, data.Config.CmjMinBaselineSessions, []);
        }
        var points = input.Cmj.Select(test =>
        {
            var at = CmjChange.Compute(input.Cmj, test.Date, data.Config, consented: true);
            bool hasBaseline = at.BaselineCm is not null;
            return new CmjPointDto(test.Date, test.JumpHeightCm, test.RsiMod, Round(at.BaselineCm, 1), Round(at.SwcCm, 2),
                Round(at.TypicalErrorCm, 2), Round(at.ChangePct, 1), Round(at.DeviationSd, 2), at.IsWithinNoise,
                hasBaseline ? Wording.Cmj(at) : "building baseline");
        }).ToList();
        return new CmjViewDto(today.Availability.ToString(), today.Baseline.Have, today.Baseline.Need, points);
    }

    // ------------------------------------------------------------ Medical and growth (role-gated, audit-logged by the endpoint)

    public static MedicalViewDto Medical(SquadData data, Athlete a, CurrentUser user)
    {
        // Health & medical consent covers injuries and growth: after a withdrawal nothing is shown (POPIA s11).
        if (!data.HasConsent(a, ConsentType.HealthMedical))
        {
            return new MedicalViewDto(MetricAvailability.NotConsented.ToString(), []);
        }
        bool notes = user.CanReadMedicalNotes(a.Id);
        var injuries = data.Injuries.Where(i => i.AthleteId == a.Id).OrderByDescending(i => i.DateOfInjury).Select(i =>
        {
            RtpDto? rtp = i.RtpCase is { } r
                ? new RtpDto(r.Stage.ToString(), r.StageEnteredOn, r.PhysioSignOffUtc is not null && r.PerformanceSignOffUtc is not null,
                    [.. data.RtpCriteria.Where(c => c.RtpCaseId == r.Id).Select(c => new RtpCriterionDto(c.Metric.ToString(), c.Operator.ToString(), c.Target))])
                : null;
            return new InjuryDto(i.Id, i.DateOfInjury, i.BodyRegion, i.Type, i.Severity.ToString(), i.Mechanism, i.ExpectedReturn, i.ReturnedOn,
                notes ? i.Notes : null, rtp);
        }).ToList();
        return new MedicalViewDto(MetricAvailability.Available.ToString(), injuries);
    }

    public static GrowthViewDto Growth(SquadData data, Athlete a)
    {
        var config = data.Config;
        if (!a.IsMinorOn(data.Today))
        {
            return new GrowthViewDto(MetricAvailability.NotApplicable.ToString(), [], null, false, config.RapidGrowthCmPerYear,
                "The growth tracker is for under-18 athletes.");
        }
        if (!data.HasConsent(a, ConsentType.HealthMedical))
        {
            return new GrowthViewDto(MetricAvailability.NotConsented.ToString(), [], null, false, config.RapidGrowthCmPerYear, "Not available for this athlete.");
        }
        var measurements = data.Growth.Where(g => g.AthleteId == a.Id).OrderBy(g => g.Date).ToList();
        var velocity = GrowthVelocity.Latest(measurements.Select(m => new GrowthPoint(m.Date, m.StandingHeightCm)), config);
        string note = velocity.IsRapid
            ? "Growing fast: fast growth around peak height velocity is linked to growth-related injuries. Worth a conversation about load, not a diagnosis."
            : "Re-measure every 3–4 months. Never shown on squad or public leaderboards.";
        return new GrowthViewDto(velocity.Availability.ToString(),
            [.. measurements.Select(m => new GrowthMeasurementDto(m.Date, m.StandingHeightCm, m.Source))],
            Round(velocity.VelocityCmPerYear, 2), velocity.IsRapid, config.RapidGrowthCmPerYear, note);
    }

    private static double? Round(double? value, int digits = 1) => value is double v ? Math.Round(v, digits) : null;
}
