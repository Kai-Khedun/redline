using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Redline.Analytics;
using Redline.Api.Auth;
using Redline.Api.Contracts;
using Redline.Api.Planner;
using Redline.Api.Pulse;
using Redline.Api.Runs;

[assembly: SupportedOSPlatform("browser")]

namespace Redline.Browser;

/// <summary>The program's start. It has nothing to do: JavaScript calls <see cref="Engine"/>.</summary>
internal static class Program
{
    private static void Main()
    {
    }
}

/// <summary>An answer: what was asked for, or what was wrong with the question in plain words.</summary>
internal sealed record Answer<T>(T? Body, string? Problem);

/// <summary>Reads and writes JSON without reflection, so the unused parts of .NET can be left out of the download.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PlannerInput))]
[JsonSerializable(typeof(Dictionary<string, double>))]
[JsonSerializable(typeof(PlannerRequestDto))]
[JsonSerializable(typeof(Answer<PlannerResponseDto>))]
[JsonSerializable(typeof(RunUploadDto))]
[JsonSerializable(typeof(Answer<RunDto>))]
[JsonSerializable(typeof(PulseBatchDto))]
internal sealed partial class EngineJson : JsonSerializerContext;

/// <summary>What the online copy asks the engine to do (web/src/online/engine.worker.ts). Questions and answers are JSON.</summary>
internal static partial class Engine
{
    private static AnalyticsConfig _config = AnalyticsConfig.Default;
    private static PlannerInput? _squad;
    private static PulsePlayback? _replay;

    /// <summary>The club's own thresholds, as the API recorded them.</summary>
    [JSExport]
    internal static void LoadThresholds(string thresholds) =>
        _config = AnalyticsConfig.FromOverrides(Read(thresholds, EngineJson.Default.DictionaryStringDouble));

    /// <summary>What the planner needs: each player's load history, as the API recorded it.</summary>
    [JSExport]
    internal static void LoadSquad(string plannerInput) => _squad = Read(plannerInput, EngineJson.Default.PlannerInput);

    /// <summary>The week planner's answer for one role (POST /api/planner/project).</summary>
    [JSExport]
    internal static string ProjectPlan(string role, string request)
    {
        var user = new CurrentUser(Enum.Parse<UserRole>(role), null, "online");
        var body = PlannerEngine.Project(_squad!, Read(request, EngineJson.Default.PlannerRequestDto), _config, user.CanReadHealthDetail, out string? problem);
        return JsonSerializer.Serialize(new Answer<PlannerResponseDto>(body, problem), EngineJson.Default.AnswerPlannerResponseDto);
    }

    /// <summary>Reads a GPS file (POST /api/runs/preview). The file never leaves the visitor's device.</summary>
    [JSExport]
    internal static string ReadRun(string request)
    {
        var body = RunReader.Read(Read(request, EngineJson.Default.RunUploadDto), _config, out string? problem);
        return JsonSerializer.Serialize(new Answer<RunDto>(body, problem), EngineJson.Default.AnswerRunDto);
    }

    /// <summary>Opens a prepared match, paused at the start, and returns the first frame.</summary>
    [JSExport]
    internal static string OpenReplay(byte[] file)
    {
        _replay = new PulsePlayback(ReplayFile.Read(file));
        return Write(PulseStream.JumpTo(_replay, 0))!;
    }

    [JSExport]
    internal static string? Play() => Write(PulseStream.Play(_replay!));

    [JSExport]
    internal static void Pause() => PulseStream.Pause(_replay!);

    [JSExport]
    internal static string? Seek(double replayTimeS) => Write(PulseStream.Seek(_replay!, replayTimeS));

    [JSExport]
    internal static void SetSpeed(double speed) => PulseStream.SetSpeed(_replay!, speed);

    /// <summary>The frames to show after this much time has passed, or null when there is nothing new.</summary>
    [JSExport]
    internal static string? Tick(double elapsedS) => Write(PulseStream.Tick(_replay!, elapsedS));

    private static string? Write(PulseBatchDto? batch) => batch is null ? null : JsonSerializer.Serialize(batch, EngineJson.Default.PulseBatchDto);

    private static T Read<T>(string json, JsonTypeInfo<T> type) => JsonSerializer.Deserialize(json, type) ?? throw new JsonException("Expected a value.");
}
