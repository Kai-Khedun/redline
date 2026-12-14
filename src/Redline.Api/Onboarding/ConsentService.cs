using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Redline.Api.Contracts;
using Redline.Domain;
using Redline.Infrastructure;

namespace Redline.Api.Onboarding;

/// <summary>
/// The one place consent choices are applied, used by onboarding and by the athlete's Consent Centre (brief §4.5, §4.6):
///   adults: every change is a new versioned, timestamped consent record (append-only);
///   under-18s (POPIA ss34–35): switching something off takes effect at once; switching something on becomes a request
///   that only a parent or guardian can confirm, with their own link.
/// </summary>
public static class ConsentService
{
    /// <summary>The outcome: an error for the user, or the guardian link created (demo: shown instead of emailed).</summary>
    public sealed record Outcome(string? Error, string? GuardianLink);

    /// <summary>Parses "type → yes/no" for every consent type; null if a type is missing or unknown.</summary>
    public static Dictionary<ConsentType, bool>? Parse(IReadOnlyDictionary<string, bool>? raw)
    {
        if (raw is null)
        {
            return null;
        }
        var parsed = new Dictionary<ConsentType, bool>();
        foreach (var (key, value) in raw)
        {
            if (int.TryParse(key, out _) || !Enum.TryParse<ConsentType>(key, true, out var type) || !Enum.IsDefined(type))
            {
                return null;
            }
            parsed[type] = value;
        }
        return Enum.GetValues<ConsentType>().All(parsed.ContainsKey) ? parsed : null;
    }

    /// <summary>Applies the athlete's choices (see the class summary) and saves. The caller drops the squad cache.</summary>
    public static async Task<Outcome> ApplyAsync(RedlineDbContext db, int athleteId, bool isMinor, IReadOnlyDictionary<ConsentType, bool> choices,
        GuardianDto? newGuardian, DateTime now, CancellationToken ct)
    {
        var latest = await OnboardingRules.LatestConsentsAsync(db, athleteId, now, ct);
        if (!isMinor)
        {
            foreach (var (type, granted) in choices)
            {
                // A new record whenever the decision changes, the notice changed, or the last word wasn't the athlete's own
                // (a guardian's choice from before they turned 18 never stands in for theirs).
                if (!latest.TryGetValue(type, out var current) || current.Granted != granted || current.Version != OnboardingRules.ConsentVersion
                    || current.GivenBy != ConsentGivenBy.Self)
                {
                    db.ConsentRecords.Add(Record(athleteId, type, granted, ConsentGivenBy.Self, null, now));
                }
            }
            await db.SaveChangesAsync(ct);
            await RefreshStepsAsync(db, athleteId, isMinor, now, ct);
            return new Outcome(null, null);
        }

        var pendingRows = await db.ConsentRequests.Where(r => r.AthleteId == athleteId && r.ResolvedUtc == null).ToListAsync(ct);
        var guardian = await db.Guardians.Where(g => g.AthleteId == athleteId).OrderBy(g => g.Id).FirstOrDefaultAsync(ct);
        bool asksForSomething = choices.Any(c => c.Value && !OnboardingRules.IsActive(latest.GetValueOrDefault(c.Key), isMinor: true));
        if (asksForSomething && guardian is null)
        {
            if (newGuardian is not { } g || string.IsNullOrWhiteSpace(g.Name) || string.IsNullOrWhiteSpace(g.Relationship) || !MailAddress.TryCreate(g.Email, out _))
            {
                return new Outcome("You're under 18, so a parent or guardian needs to confirm your choices: give their name, email and relationship to you.", null);
            }
            guardian = new Guardian { AthleteId = athleteId, Name = g.Name.Trim(), Email = g.Email.Trim(), Relationship = g.Relationship.Trim() };
            db.Guardians.Add(guardian);
            await db.SaveChangesAsync(ct);
        }
        foreach (var (type, granted) in choices)
        {
            bool active = OnboardingRules.IsActive(latest.GetValueOrDefault(type), isMinor: true);
            var pending = pendingRows.FirstOrDefault(r => r.ConsentType == type);
            if (!granted)
            {
                if (active)
                {
                    db.ConsentRecords.Add(Record(athleteId, type, false, ConsentGivenBy.Self, null, now)); // a withdrawal never waits
                }
                if (pending is not null)
                {
                    pending.ResolvedUtc = now; // the athlete changed their mind before the guardian answered
                    pending.Approved = false;
                }
            }
            else if (!active && pending is null)
            {
                db.ConsentRequests.Add(new ConsentRequest { AthleteId = athleteId, ConsentType = type, Version = OnboardingRules.ConsentVersion, RequestedUtc = now });
            }
        }
        await db.SaveChangesAsync(ct);
        await RefreshStepsAsync(db, athleteId, isMinor, now, ct);
        string? link = null;
        if (guardian is not null && await db.ConsentRequests.AnyAsync(r => r.AthleteId == athleteId && r.ResolvedUtc == null, ct))
        {
            var (token, _) = await InviteTokens.IssueAsync(db, athleteId, InviteKind.Guardian, guardian.Id, now, ct);
            await db.SaveChangesAsync(ct);
            link = $"/guardian/{token}";
        }
        return new Outcome(null, link);
    }

    /// <summary>Re-gates the consent-dependent onboarding steps after a change (and saves).</summary>
    public static async Task RefreshStepsAsync(RedlineDbContext db, int athleteId, bool isMinor, DateTime now, CancellationToken ct)
    {
        var latest = await OnboardingRules.LatestConsentsAsync(db, athleteId, now, ct);
        var pending = (await db.ConsentRequests.Where(r => r.AthleteId == athleteId && r.ResolvedUtc == null).Select(r => r.ConsentType).ToListAsync(ct)).ToHashSet();
        var active = Enum.GetValues<ConsentType>().ToDictionary(t => t, t => OnboardingRules.IsActive(latest.GetValueOrDefault(t), isMinor));
        await OnboardingRules.RefreshConsentStepsAsync(db, athleteId, active, pending, isMinor, now, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Whether one consent type is active now (the minor rule included).</summary>
    public static async Task<bool> IsActiveAsync(RedlineDbContext db, int athleteId, bool isMinor, ConsentType type, DateTime now, CancellationToken ct) =>
        OnboardingRules.IsActive((await OnboardingRules.LatestConsentsAsync(db, athleteId, now, ct)).GetValueOrDefault(type), isMinor);

    /// <summary>A consent record at the current notice version.</summary>
    public static ConsentRecord Record(int athleteId, ConsentType type, bool granted, ConsentGivenBy by, int? guardianId, DateTime now) => new()
    {
        AthleteId = athleteId,
        ConsentType = type,
        Granted = granted,
        Version = OnboardingRules.ConsentVersion,
        TimestampUtc = now,
        GivenBy = by,
        GuardianId = guardianId,
    };

    /// <summary>Current choice per type (with pending requests). "Granted" follows the minor rule.</summary>
    public static async Task<List<ConsentChoiceDto>> ChoicesAsync(RedlineDbContext db, int athleteId, bool isMinor, DateTime now, CancellationToken ct)
    {
        var latest = await OnboardingRules.LatestConsentsAsync(db, athleteId, now, ct);
        var pending = await db.ConsentRequests.Where(r => r.AthleteId == athleteId && r.ResolvedUtc == null).Select(r => r.ConsentType).ToListAsync(ct);
        return [.. Enum.GetValues<ConsentType>().Select(t => latest.TryGetValue(t, out var r)
            ? new ConsentChoiceDto(t.ToString(), OnboardingRules.IsActive(r, isMinor), pending.Contains(t), r.GivenBy.ToString(), r.TimestampUtc)
            : new ConsentChoiceDto(t.ToString(), false, pending.Contains(t), null, null))];
    }
}
