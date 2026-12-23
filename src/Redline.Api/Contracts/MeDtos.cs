namespace Redline.Api.Contracts;

/// <summary>The athlete app's home (brief §4.6): today's check-in, sessions to rate, and the week. Own data only.</summary>
/// <param name="WellnessAllowed">HRV &amp; wellness consent is active (the check-in is asked for only then).</param>
/// <param name="PerformanceAllowed">GPS &amp; performance consent is active (session ratings and load).</param>
/// <param name="Today">The demo's today.</param>
/// <param name="CheckIn">Today's check-in, if done.</param>
/// <param name="Sessions">Today's and yesterday's sessions, with any rating given.</param>
/// <param name="Week">The last 7 days.</param>
public sealed record MeDto(
    int AthleteId,
    string FirstName,
    bool IsMinor,
    DateOnly Today,
    bool WellnessAllowed,
    bool PerformanceAllowed,
    CheckInDto? CheckIn,
    string? Reminder,
    IReadOnlyList<SessionToRateDto> Sessions,
    MyWeekDto Week,
    MyRtpDto? Rtp);

/// <summary>
/// The athlete's own return to play, in plain words (an open case, or one closed in the last weeks). Without health &amp;
/// medical consent only the stage is shown (<paramref name="DataAvailability"/> = NotConsented).
/// </summary>
/// <param name="Stage">Stage key (Injured … ReturnToPerformance).</param>
/// <param name="StageText">What the stage means, for the athlete.</param>
/// <param name="Guides">The staff's guides, each as a % of the athlete's own level before the injury.</param>
/// <param name="PhysioSignedOff">The physio has signed off "return to performance".</param>
/// <param name="PerformanceSignedOff">The head of performance has signed off.</param>
/// <param name="PhysioPlayerView">What the athlete told the physio about returning at sign-off (Ready, NotSure), if asked yet.</param>
/// <param name="PerformancePlayerView">What the athlete told the head of performance.</param>
public sealed record MyRtpDto(string Stage, string StageTitle, string StageText, int DaysInStage, string? BodyRegion, string DataAvailability,
    IReadOnlyList<MyRtpGuideDto> Guides, bool PhysioSignedOff, bool PerformanceSignedOff, string? PhysioPlayerView, string? PerformancePlayerView, bool Closed);

/// <summary>One guide: e.g. top speed at 93% of the athlete's pre-injury level, the staff aiming for 90%.</summary>
/// <param name="Missing">Why there is no value yet, in plain words.</param>
public sealed record MyRtpGuideDto(string Title, double TargetPct, double? ValuePct, bool? Reached, string? Missing);

/// <summary>A morning check-in: five 1–5 answers (higher is better) and optional sleep hours and HRV.</summary>
public sealed record CheckInDto(int Fatigue, int Sleep, int Soreness, int Stress, int Mood, double? SleepHours, double? RmssdMs, int? RestingHr);

/// <summary>A session the athlete took part in.</summary>
/// <param name="Rpe">The athlete's rating (CR-10), or null if not rated yet.</param>
public sealed record SessionToRateDto(int SessionId, DateOnly Date, string Title, int DurationMin, int? Rpe);

/// <summary>The athlete's own week; never compared with anyone else.</summary>
/// <param name="Days">Each of the last 7 days.</param>
/// <param name="ThisWeekAu">Load over the last 7 days (null without performance consent, or before a full week of history).</param>
/// <param name="LastWeekAu">Load over the 7 days before (null without two full weeks of history).</param>
/// <param name="CheckIns">Check-ins done in the last 7 days.</param>
public sealed record MyWeekDto(IReadOnlyList<MyDayDto> Days, double? ThisWeekAu, double? LastWeekAu, int Sessions, int CheckIns);

/// <summary>One day of the athlete's week.</summary>
/// <param name="LoadAu">Session load that day (null without performance consent).</param>
/// <param name="WellnessMean">Mean of the five answers (1–5), or null if no check-in.</param>
public sealed record MyDayDto(DateOnly Date, double? LoadAu, double? WellnessMean);

/// <summary>Rate a session: how hard it felt on the CR-10 scale (brief §4.6).</summary>
public sealed record RpeDto(int SessionId, int Rpe);

/// <summary>The Consent Centre (brief §4.6): current choices, pending guardian confirmations and the full history.</summary>
/// <param name="GuardianLink">Set when a change just created a guardian request (demo: shown instead of emailed).</param>
/// <param name="TurnedEighteen">An adult whose guardian had said yes to something: those choices no longer count, and the
/// athlete is asked to choose for themselves.</param>
public sealed record ConsentCentreDto(bool IsMinor, string ConsentVersion, IReadOnlyList<ConsentChoiceDto> Choices, GuardianDto? Guardian,
    IReadOnlyList<ConsentHistoryDto> History, string? GuardianLink, bool TurnedEighteen);

/// <summary>One consent decision, newest first.</summary>
public sealed record ConsentHistoryDto(string Type, bool Granted, string GivenBy, DateTime TimestampUtc, string Version);
