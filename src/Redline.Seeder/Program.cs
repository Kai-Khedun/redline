using System.Globalization;
using Npgsql;
using Redline.Infrastructure;
using Redline.Seeder;
using Redline.Seeder.Generation;
using Redline.Seeder.Reporting;
using Redline.Seeder.Tracking;
using Redline.Infrastructure.Tracking;

// Usage: dotnet run --project src/Redline.Seeder -- --seed 2026 --weeks 20 [--as-of 2026-12-09] [--reset] [--no-db] [--connection "..."]
//        dotnet run --project src/Redline.Seeder -- import-tracking ...   (see TrackingImportCommand)

const string DefaultConnection = "Host=localhost;Port=5432;Database=redline;Username=redline;Password=redline_dev";

if (args.Length > 0 && args[0] == TrackingImportCommand.Verb)
{
    return TrackingImportCommand.Run(args, Console.Out);
}

SeederOptions options;
try
{
    options = SeederOptions.Parse(args);
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine(SeederOptions.Usage);
    return 64;
}

var settings = new GeneratorSettings(options.Seed, options.Weeks, options.AsOf);
SeedDataset data;
try
{
    data = SeasonGenerator.Generate(settings);
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 64;
}

var report = SanityReport.Build(data);
Console.WriteLine(report.Text);
if (!report.Passed)
{
    Console.Error.WriteLine("Sanity report failed: the database was not touched.");
    return 1;
}
if (options.NoDb)
{
    return 0;
}

string connectionString = options.ConnectionString
    ?? Environment.GetEnvironmentVariable("ConnectionStrings__" + DependencyInjection.ConnectionStringName)
    ?? DefaultConnection;

// Postgres may still be starting (docker compose): retry the connection briefly.
for (int attempt = 1; ; attempt++)
{
    try
    {
        await using var db = DependencyInjection.CreateContext(connectionString);
        var outcome = await DatabaseSeeder.SeedAsync(db, data, options.Reset, Console.Out);
        if (outcome != SeedOutcome.Conflict)
        {
            // Replays for The Pulse: register any tracking dataset folder not yet in the database.
            string? trackingRoot = TrackingPaths.Resolve(Environment.GetEnvironmentVariable("Tracking__Directory"), AppContext.BaseDirectory);
            await TrackingRegistration.EnsureAsync(db, trackingRoot, Console.Out);
        }
        switch (outcome)
        {
            case SeedOutcome.Seeded:
                Console.WriteLine($"Seeded {data.Athletes.Count} athletes, {data.Sessions.Count} sessions (as-of {data.AsOfDate:yyyy-MM-dd}).");
                return 0;
            case SeedOutcome.AlreadySeeded:
                Console.WriteLine("Database already holds this dataset: nothing new to seed.");
                return 0;
            default:
                Console.Error.WriteLine("The database holds different data. Re-run with --reset to replace it.");
                return 2;
        }
    }
    catch (NpgsqlException ex) when (attempt < 10)
    {
        Console.Error.WriteLine($"Database not reachable yet (attempt {attempt}/10): {ex.Message}");
        await Task.Delay(TimeSpan.FromSeconds(2));
    }
}

internal sealed record SeederOptions(int Seed, int Weeks, DateOnly AsOf, bool Reset, bool NoDb, string? ConnectionString)
{
    public const string Usage =
        "Usage: Redline.Seeder [--seed 2026] [--weeks 20] [--as-of 2026-12-09] [--reset] [--no-db] [--connection \"Host=...\"]";

    public static SeederOptions Parse(string[] args)
    {
        var defaults = GeneratorSettings.Default;
        int seed = defaults.Seed;
        int weeks = defaults.Weeks;
        DateOnly asOf = defaults.AsOf;
        bool reset = false;
        bool noDb = false;
        string? connection = null;

        for (int i = 0; i < args.Length; i++)
        {
            string Value() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value.");
            switch (args[i])
            {
                case "--seed":
                    seed = int.Parse(Value(), CultureInfo.InvariantCulture);
                    break;
                case "--weeks":
                    weeks = int.Parse(Value(), CultureInfo.InvariantCulture);
                    break;
                case "--as-of":
                    asOf = DateOnly.ParseExact(Value(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    break;
                case "--reset":
                    reset = true;
                    break;
                case "--no-db":
                    noDb = true;
                    break;
                case "--connection":
                    connection = Value();
                    break;
                default:
                    throw new ArgumentException($"Unknown argument: {args[i]}");
            }
        }
        return new SeederOptions(seed, weeks, asOf, reset, noDb, connection);
    }
}
