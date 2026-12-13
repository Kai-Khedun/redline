using Redline.Domain;
using Redline.Infrastructure.Tracking;
using Redline.Seeder.Model;

namespace Redline.Seeder.Tracking;

/// <summary>
/// Dresses an open tracking dataset in fictional names (brief §7.8): the home side wears Durban Breakers names and
/// shirt numbers, the away side becomes a fictional opponent. The UI still labels the replay as open tracking data
/// with fictional names, and the replay never feeds the squad's season data.
/// </summary>
internal static class FictionalNames
{
    /// <summary>The fictional opponent for the replay.</summary>
    public const string AwayTeamName = "Karoo Kestrels";

    /// <summary>Short name used for away players, e.g. "Kestrels #10".</summary>
    public const string AwayShortName = "Kestrels";

    /// <summary>
    /// Players whose season storyline would clash with appearing in a match replay: the two storyline players a demo
    /// viewer has just seen flagged (Sipho, Thabo), injured or in return to play (Mandla, Liam), the U18 academy player
    /// (Kayden), and the two athletes with consent stories (Dylan, Jason).
    /// </summary>
    private static readonly HashSet<string> NotInReplay =
        [Roster.Sipho, Roster.Thabo, Roster.Mandla, Roster.Liam, Roster.Kayden, Roster.Dylan, Roster.Jason];

    /// <summary>
    /// Source role/position group → roster groups to take names from, nearest first. Goalkeepers only ever get
    /// goalkeeper names and outfield players only outfield names. (SkillCorner puts goalkeepers in group "Other".)
    /// </summary>
    private static Position[] Preference(TrackedPlayer player) => (player.Role, player.PositionGroup) switch
    {
        ("GK", _) or (_, "Goalkeeper") => [Position.GK],
        (_, "Central Defender") => [Position.CB, Position.FB, Position.CM],
        (_, "Full Back" or "Wing Back") => [Position.FB, Position.CB, Position.W, Position.CM],
        (_, "Midfield") => [Position.CM, Position.W, Position.FB, Position.CB, Position.FW],
        (_, "Wide Attacker") => [Position.W, Position.FW, Position.CM, Position.FB],
        (_, "Center Forward") => [Position.FW, Position.W, Position.CM],
        _ => [Position.CM, Position.W, Position.FB, Position.CB, Position.FW],
    };

    /// <summary>Returns the manifest with fictional team and player names.</summary>
    public static NormalisedTracking Apply(NormalisedTracking tracking)
    {
        var pool = Roster.Players.Where(p => !NotInReplay.Contains(p.Key)).OrderBy(p => p.Position).ThenBy(p => p.DepthRank).ToList();
        var renamed = new List<TrackedPlayer>();

        // Home players in kick-off order: each takes the next unused name from the nearest position group.
        foreach (var player in tracking.Manifest.Players)
        {
            if (player.Team == TeamSide.Away)
            {
                renamed.Add(player with { DisplayName = $"{AwayShortName} #{player.ShirtNumber}" });
                continue;
            }
            var preference = Preference(player);
            var name = preference.Select(group => pool.FirstOrDefault(p => p.Position == group)).FirstOrDefault(p => p is not null)
                ?? (preference[0] == Position.GK ? null : pool.FirstOrDefault(p => p.Position != Position.GK)) // any outfield name left
                ?? throw new InvalidOperationException($"No fictional name left for home #{player.ShirtNumber} ({player.Role}).");
            pool.Remove(name);
            renamed.Add(player with { ShirtNumber = name.Shirt, DisplayName = $"{name.FirstName} {name.LastName}" });
        }

        var manifest = tracking.Manifest with
        {
            HomeTeamName = Roster.ClubName,
            AwayTeamName = AwayTeamName,
            Players = renamed,
        };
        return tracking with { Manifest = manifest };
    }
}
