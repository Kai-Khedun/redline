using Redline.Analytics;

namespace Redline.Api.Views;

/// <summary>Whether a value is there, in words the reader's role may see.</summary>
public static class AvailabilityText
{
    /// <summary>
    /// Roles without health detail never learn that an athlete declined consent: "NotConsented" becomes a neutral
    /// "NotAvailable" (review rule 17; consent must stay voluntary and free of selection pressure).
    /// </summary>
    public static string For(MetricAvailability availability, bool fullDetail) =>
        !fullDetail && availability == MetricAvailability.NotConsented ? "NotAvailable" : availability.ToString();
}
