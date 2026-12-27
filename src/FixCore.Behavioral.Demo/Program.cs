using System.Text.Json;
using FixCore.Behavioral;
using FixCore.Behavioral.Infrastructure;

namespace FixCore.Behavioral.Demo;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var opts = CliOptions.Parse(args);
        if (opts is null) { PrintUsage(); return 2; }

        return opts.Synthetic
            ? await RunSyntheticAsync(opts)
            : await RunAgainstDatabaseAsync(opts);
    }

    private static async Task<int> RunAgainstDatabaseAsync(CliOptions opts)
    {
        var reader = new SqliteBehavioralTelemetryReader(opts.DatabasePath);

        if (!File.Exists(reader.DatabasePath))
        {
            Console.Error.WriteLine(
                $"FixCore database not found at {reader.DatabasePath}.");
            Console.Error.WriteLine(
                "Use --synthetic to run the engine against generated telemetry, " +
                "or pass --db <path> to point at another fixcore.db.");
            return 1;
        }

        var systemId = opts.SystemId ?? await reader.GetLocalSystemIdAsync();
        if (string.IsNullOrEmpty(systemId))
        {
            Console.Error.WriteLine(
                "No Systems row in the database. Has FixCore collected any telemetry yet?");
            return 1;
        }

        Console.Error.WriteLine($"Reading from {reader.DatabasePath}");
        Console.Error.WriteLine($"SystemId: {systemId}");
        Console.Error.WriteLine($"Window:   last {opts.Hours:F0} h");
        Console.Error.WriteLine(opts.AllCategories
            ? "Filter:   all sensor categories"
            : $"Filter:   malware-relevant categories ({string.Join(", ", BehavioralSensorFilter.MalwareRelevant)})");
        Console.Error.WriteLine();

        var sensors = await reader.ListSensorsAsync(systemId);
        var scanned = opts.AllCategories
            ? sensors
            : sensors.Where(s => BehavioralSensorFilter.MalwareRelevant.Contains(s.Category)).ToArray();

        Console.Error.WriteLine($"Scanning {scanned.Count} of {sensors.Count} sensor(s)…");

        var engine = new BehavioralFindingEngine();
        var now = DateTimeOffset.UtcNow;
        var from = now - TimeSpan.FromHours(opts.Hours);
        var findings = new List<BehavioralFinding>();

        foreach (var sensor in scanned)
        {
            var series = await reader.GetTimeSeriesAsync(
                sensor.SystemId, sensor.SensorId, from, now, maximumPoints: 100_000);
            findings.AddRange(engine.Analyze(sensor, series));
        }

        WriteFindings(findings, opts.OutputPath);
        Console.Error.WriteLine();
        Console.Error.WriteLine($"Done. {findings.Count} finding(s) emitted.");
        return 0;
    }

    private static async Task<int> RunSyntheticAsync(CliOptions opts)
    {
        Console.Error.WriteLine("Running against generated telemetry (--synthetic).");
        var engine = new BehavioralFindingEngine();
        var findings = new List<BehavioralFinding>();

        foreach (var scenario in SyntheticTelemetry.Scenarios())
            findings.AddRange(engine.Analyze(scenario.Sensor, scenario.Samples));

        WriteFindings(findings, opts.OutputPath);
        Console.Error.WriteLine();
        Console.Error.WriteLine($"Done. {findings.Count} finding(s) emitted.");
        await Task.CompletedTask;
        return 0;
    }

    private static void WriteFindings(IReadOnlyList<BehavioralFinding> findings, string? outPath)
    {
        var jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        };
        var json = JsonSerializer.Serialize(findings, jsonOptions);

        if (!string.IsNullOrEmpty(outPath))
        {
            File.WriteAllText(outPath, json);
            Console.Error.WriteLine($"Wrote {outPath}");
        }

        Console.WriteLine(json);
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("""
            fixcore-behavioral-demo

            Reads FixCore's own SQLite telemetry (Sensors + SensorSamples) and emits
            behavioural-anomaly findings as JSON on stdout. Read-only, non-destructive.

            Usage:
              fixcore-behavioral-demo [--db <path>] [--system <id>] [--hours N]
                                      [--all-categories] [--out findings.json]
              fixcore-behavioral-demo --synthetic [--out findings.json]

            Defaults:
              --db               %LocalAppData%\FixCore\data\fixcore.db
              --system           most-recently-seen system in the database
              --hours            24
              --all-categories   off (scans only Load, Throughput, Memory, Power, Temperature)
            """);
    }
}

internal sealed record CliOptions(
    string? DatabasePath,
    string? SystemId,
    double Hours,
    string? OutputPath,
    bool Synthetic,
    bool AllCategories)
{
    public static CliOptions? Parse(string[] args)
    {
        string? db = null, system = null, output = null;
        double hours = 24;
        bool synthetic = false, allCategories = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--db" when i + 1 < args.Length: db = args[++i]; break;
                case "--system" when i + 1 < args.Length: system = args[++i]; break;
                case "--hours" when i + 1 < args.Length:
                    if (!double.TryParse(args[++i], System.Globalization.CultureInfo.InvariantCulture, out hours))
                        return null;
                    break;
                case "--out" when i + 1 < args.Length: output = args[++i]; break;
                case "--synthetic": synthetic = true; break;
                case "--all-categories": allCategories = true; break;
                case "-h": case "--help": return null;
                default: return null;
            }
        }
        return new CliOptions(db, system, hours, output, synthetic, allCategories);
    }
}
