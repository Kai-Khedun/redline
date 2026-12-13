namespace Redline.Infrastructure.Tracking;

/// <summary>Finds the folder that holds normalised tracking datasets (one sub-folder per dataset).</summary>
public static class TrackingPaths
{
    /// <summary>Configuration key (environment variable <c>Tracking__Directory</c>).</summary>
    public const string ConfigKey = "Tracking:Directory";

    /// <summary>Folder inside the repository: data/tracking.</summary>
    private static readonly string RelativeFolder = Path.Combine("data", "tracking");

    /// <summary>
    /// The configured folder if one is set; otherwise the first data/tracking found walking up from
    /// <paramref name="startDirectory"/> (so local runs and tests find the repository's copy without a hard-coded path).
    /// Returns null when there is none.
    /// </summary>
    public static string? Resolve(string? configured, string startDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Directory.Exists(configured) ? Path.GetFullPath(configured) : null;
        }
        for (var dir = new DirectoryInfo(startDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, RelativeFolder);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }

    /// <summary>Every dataset folder (a sub-folder with a manifest) under <paramref name="root"/>, by name.</summary>
    public static IReadOnlyList<string> Datasets(string root) =>
        [.. Directory.EnumerateDirectories(root)
            .Where(d => File.Exists(Path.Combine(d, TrackingStore.ManifestFile)))
            .Order(StringComparer.Ordinal)];
}
