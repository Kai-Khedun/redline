using Redline.Analytics;
using Redline.Analytics.Explain;
using Redline.Analytics.Load;
using Redline.Analytics.Readiness;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Data;
using Redline.Domain;

namespace Redline.Api.Views;

/// <summary>
/// "Your line" for a player: each area as one plain sentence and, for roles that may see the numbers, a line over the
/// player's own usual range (see <see cref="UsualLine"/>). A Coach gets the sentence for mornings and heart-rate
/// variability, never the line: those are health data (POPIA s26).
/// </summary>
public static class UsualLines
{
    /// <summary>Four weeks: long enough to see a habit, short enough to read each day.</summary>
    private const int Days = 28;
    /// <summary>Jump tests are weekly, so four weeks would only be four dots.</summary>
    private const int JumpTests = 10;

    /// <summary>What needs a look comes first.</summary>
    private static readonly string[] MostUrgentFirst = ["Red", "Amber", LoadLevel, "Context", "Green"];
    private const string LoadLevel = "Load";

    private static readonly Dictionary<string, string> NothingRecent = new()
    {
        ["mornings"] = "No check-in today",
        ["heart"] = "Too few heart-rate readings this week",
        ["jump"] = "No jump test in the last week",
    };

    public static UsualLinesDto Build(SquadData data, Athlete a, CurrentUser user)
    {
        bool full = user.CanReadHealthDetail(a.Id);
        var day = data.Analyse(a, data.Today);
        var input = data.InputFor(a, data.Today);
        DateOnly from = data.Today.AddDays(-(Days - 1));

        UsualLineDto Area(ReadinessDomain domain, string key, string unit, HistoryProgress history, Func<IReadOnlyList<UsualPoint>> points)
        {
            var signal = RoleText.Domain(day.Readiness.Domains.Single(d => d.Domain == domain), day.Cmj, full);
            bool numbers = full || !RoleText.IsHealthDomain(domain);
            bool consented = RoleText.IsHealthDomain(domain) ? input.WellnessAndHrvConsented : input.PerformanceConsented;
            // How far along a baseline is only means something while it is being built. At any other time it would be another
            // way to notice a declined consent.
            bool building = numbers && signal.Availability == nameof(MetricAvailability.BuildingBaseline);
            // Someone who sees the line also gets told why its newest day has no answer.
            string text = full && signal.Availability == nameof(MetricAvailability.NoRecentData) ? NothingRecent[key] : signal.Plain;
            return new UsualLineDto(key, signal.Level, signal.Availability, text, signal.Reason, numbers,
                building ? history.Have : 0, building ? history.Need : 0, unit, numbers && consented ? Dto(points()) : []);
        }

        List<UsualLineDto> lines =
        [
            Area(ReadinessDomain.Wellness, "mornings", "SD", day.Wellness.Baseline, () => UsualLine.Mornings(input.Wellness, from, data.Today, data.Config)),
            Area(ReadinessDomain.Hrv, "heart", "ln ms", day.Hrv.BaselineValues, () => UsualLine.HeartRateVariability(input.Hrv, input.HistoryStart, from, data.Today, data.Config)),
            Area(ReadinessDomain.Cmj, "jump", "cm", day.Cmj.Baseline, () => UsualLine.Jumps(input.Cmj, data.Today, JumpTests, data.Config)),
            Training(day.Load, data.Config, full),
        ];
        var first = lines.Where(l => l.Points.Count(p => p.Value is not null && p.Low is not null) > 1)
            .OrderBy(l => Array.IndexOf(MostUrgentFirst, l.Level) is >= 0 and var place ? place : MostUrgentFirst.Length)
            .FirstOrDefault();
        return new UsualLinesDto(data.Today, first?.Key, lines);
    }

    /// <summary>
    /// The line that shows why a player is flagged, or null when this role may not see it. Training never causes a flag, so
    /// it is never given as the reason.
    /// </summary>
    public static UsualLineDto? WhyFlagged(SquadData data, Athlete a, CurrentUser user)
    {
        var lines = Build(data, a, user);
        return lines.Lines.FirstOrDefault(l => l.Key == lines.First && l.Level is "Red" or "Amber");
    }

    private static UsualLineDto Training(LoadSummary load, AnalyticsConfig config, bool full)
    {
        var ratio = load.AcwrEwma;
        var rapid = load.Flags.FirstOrDefault(f => f.Kind == LoadFlagKind.RapidIncrease);
        // With many ratings missing the line would be mostly guesswork, so it isn't drawn.
        bool shown = ratio.Availability == MetricAvailability.Available && !load.IsLowCompliance;
        bool building = ratio.Availability == MetricAvailability.BuildingBaseline;
        string level = !shown ? nameof(DomainLevel.Unavailable) : rapid is not null ? LoadLevel
            : ratio.Band == AcwrBand.Typical ? nameof(DomainLevel.Green) : nameof(DomainLevel.Context);
        return new UsualLineDto("training", level, RoleText.Availability(ratio.Availability, full), PlainWords.TrainingNow(load),
            ratio.Ratio is double r && shown ? Wording.Acwr(r, AcwrMethod.Ewma) : "", Numbers: true,
            building ? ratio.History.Have : 0, building ? ratio.History.Need : 0, "AU/day",
            shown ? Dto(UsualLine.Training(load.Daily, Days, config)) : []);
    }

    private static List<UsualPointDto> Dto(IReadOnlyList<UsualPoint> points) =>
        [.. points.Select(p => new UsualPointDto(p.Date, Round(p.Value), Round(p.Low), Round(p.High), p.Side?.ToString()))];

    private static double? Round(double? value) => value is double v ? Math.Round(v, 3) : null;
}
