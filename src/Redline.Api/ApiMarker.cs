namespace Redline.Api;

/// <summary>
/// Marks the API assembly for WebApplicationFactory in the integration tests (the seeder also has a top-level
/// <c>Program</c>, so the tests can't use that name unambiguously).
/// </summary>
public sealed class ApiMarker;
