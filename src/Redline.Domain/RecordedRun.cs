namespace Redline.Domain;

/// <summary>
/// A run an athlete recorded with their own phone or watch and chose to keep. Only the shape is stored, in metres from
/// where it started: the place on Earth (latitude and longitude) is thrown away before anything is saved, so a run can
/// never show where someone lives. Only the athlete sees it, and it never feeds the squad's load numbers.
/// </summary>
public class RecordedRun
{
    public int Id { get; set; }
    public int AthleteId { get; set; }
    public Athlete Athlete { get; set; } = null!;
    public required string Name { get; set; }
    /// <summary>Gpx, Tcx or Csv.</summary>
    public required string Source { get; set; }
    /// <summary>The day it was recorded, if the file says.</summary>
    public DateOnly? RecordedOn { get; set; }
    public double DistanceM { get; set; }
    public double DurationS { get; set; }
    /// <summary>The whole result as sent to the app (path in metres from the start), as JSON.</summary>
    public required string ResultJson { get; set; }
    public DateTime CreatedUtc { get; set; }
}
