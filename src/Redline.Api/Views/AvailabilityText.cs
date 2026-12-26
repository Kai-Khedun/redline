using Redline.Analytics;

namespace Redline.Api.Views;

/// <summary>Whether a value is there, in words the reader's role may see.</summary>
public static class AvailabilityText
{
    /// <summary>
    /// Roles without health detail never learn that an athlete declined consent (consent must stay voluntary and free of
    /// selection pressure). So every reason for a missing value reads the same to them: if a missed check-in had a name
    /// of its own, whatever has none would give the declined consent away.
    /// </summary>
    public static string For(MetricAvailability availability, bool fullDetail) =>
        !fullDetail && availability is (MetricAvailability.NotConsented or MetricAvailability.NoRecentData or MetricAvailability.NotApplicable)
            ? "NotAvailable" : availability.ToString();
}
