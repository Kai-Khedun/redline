namespace Redline.Domain;

public class Club
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>Asset key of the club crest (an original design, served by the web app).</summary>
    public string? Crest { get; set; }
    public Sport Sport { get; set; }

    public List<Squad> Squads { get; set; } = [];
}

public class Squad
{
    public int Id { get; set; }
    public int ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public required string Name { get; set; }
    /// <summary>Season label, e.g. "2026/27".</summary>
    public required string Season { get; set; }

    public List<Athlete> Athletes { get; set; } = [];
}

/// <summary>
/// Describes how the demo dataset was generated. The API uses <see cref="AsOfDate"/> as the demo's "today",
/// so the demo looks identical every time. All data up to and including <see cref="AsOfDate"/> is complete.
/// </summary>
public class SeedRun
{
    public int Id { get; set; }
    public int Seed { get; set; }
    public int Weeks { get; set; }
    public DateOnly FirstDate { get; set; }
    /// <summary>The demo's "today": the last day with data (end of day).</summary>
    public DateOnly AsOfDate { get; set; }
    public required string GeneratorVersion { get; set; }
    public DateTime SeededAtUtc { get; set; }
    /// <summary>Always true for generated data: drives the "Demo data" badge.</summary>
    public bool IsSynthetic { get; set; } = true;
}
