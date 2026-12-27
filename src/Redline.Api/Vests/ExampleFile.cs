using System.Globalization;
using System.Text;

namespace Redline.Api.Vests;

/// <summary>
/// A simulated squad's vest file in the layout real systems export, to try the import without owning vests. It says on its
/// first line that it is simulated, and Redline repeats that wherever the numbers go.
/// </summary>
public static class ExampleFile
{
    public const string FileName = "simulated-squad.csv";
    private const int Minutes = 15;
    private const double MetresPerDegree = 111_195;

    /// <summary>In the sea off Gabon, so it is nobody's street.</summary>
    private const double Latitude = -0.5, Longitude = 6.5;

    /// <summary>One vest loses its signal for 20 seconds at minute 6, to show what the import says about that.</summary>
    private const int LostFrom = 6 * 60 * SimulatedPlayer.RateHz, LostTo = LostFrom + 20 * SimulatedPlayer.RateHz;

    /// <param name="vests">Vest number and player name, as they should appear in the file.</param>
    /// <param name="losesSignal">Which of them loses its signal for a while.</param>
    public static string Write(IReadOnlyList<(string Vest, string Name)> vests, int losesSignal)
    {
        var text = new StringBuilder("# Simulated : yes\nDevice Id,Player Name,Seconds,Latitude,Longitude\n");
        for (int v = 0; v < vests.Count; v++)
        {
            var player = new SimulatedPlayer(v + 1);
            for (int i = 0; i <= Minutes * 60 * SimulatedPlayer.RateHz; i++)
            {
                var (x, y) = player.Step();
                if (v == losesSignal && i is >= LostFrom and < LostTo)
                {
                    continue;
                }
                text.Append(CultureInfo.InvariantCulture, $"{vests[v].Vest},{vests[v].Name},{i / (double)SimulatedPlayer.RateHz:0.0},{Latitude + y / MetresPerDegree:0.0000000},{Longitude + x / MetresPerDegree:0.0000000}\n");
            }
        }
        return text.ToString();
    }
}
