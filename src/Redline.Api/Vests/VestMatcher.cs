using System.Globalization;
using System.Text;
using Redline.Domain;

namespace Redline.Api.Vests;

/// <summary>Finds whose recording it is: first by the vest they are paired with, then by the name in the file. Never a guess.</summary>
public static class VestMatcher
{
    public static (Athlete? Athlete, string? MatchedBy) Find(string? vest, string? name, string fileName, IReadOnlyList<Athlete> squad, IReadOnlyList<Device> vests)
    {
        if (vest is not null && vests.FirstOrDefault(d => Letters(d.Serial) == Letters(vest))?.AthleteId is { } paired && squad.FirstOrDefault(a => a.Id == paired) is { } wearer)
        {
            return (wearer, "Vest");
        }
        // "Ndlovu, Sipho", "Sipho Ndlovu" and a file called "2026-12-09 sipho_ndlovu.csv" are all the same person. Two players with the
        // same name match nobody, and staff choose.
        foreach (string? text in new[] { name, Path.GetFileNameWithoutExtension(fileName) })
        {
            var words = Words(text);
            var same = squad.Where(a => Words(a.FullName).IsSubsetOf(words)).ToList();
            if (same.Count == 1)
            {
                return (same[0], "Name");
            }
        }
        return (null, null);
    }

    private static string Letters(string text) => new([.. text.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);

    /// <summary>The words of a name in capitals, without accents.</summary>
    private static HashSet<string> Words(string? text)
    {
        var plain = new StringBuilder();
        foreach (char c in (text ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                plain.Append(char.IsLetter(c) ? char.ToUpperInvariant(c) : ' ');
            }
        }
        return [.. plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }
}
