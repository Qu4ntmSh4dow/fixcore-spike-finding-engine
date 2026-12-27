using FixCore.Behavioral;

namespace FixCore.Behavioral.Demo;

/// Fallback telemetry so the engine can be demonstrated on a machine
/// that has not been running FixCore yet. Four deliberate scenarios
/// that map 1:1 to the four escalation bands:
///   1. Quiet CPU, nothing to see                           → no finding
///   2. Short CPU spike, last 1 min of 30-min window        → Warning (yellow)
///   3. Sustained disk-write burst, last 20 min             → High    (red steady)
///   4. Sustained, strong, rhythmic GPU-load oscillation    → Critical (red flashing)
internal static class SyntheticTelemetry
{
    public static IEnumerable<SyntheticScenario> Scenarios()
    {
        var rng = new Random(42);
        var totalMinutes = 48 * 60;

        yield return BuildScenario(
            name: "GPU temperature (quiet)",
            category: SensorCategory.Temperature, unit: "°C",
            baselineMean: 42, baselineNoise: 1.5,
            totalMinutes: totalMinutes,
            inject: _ => null,
            rng: rng);

        yield return BuildScenario(
            name: "CPU package load (short spike)",
            category: SensorCategory.Load, unit: "%",
            baselineMean: 12, baselineNoise: 4,
            totalMinutes: totalMinutes,
            inject: idx => idx >= totalMinutes - 1 ? 94 : (double?)null,
            rng: rng);

        yield return BuildScenario(
            name: "Disk C: write throughput (sustained burst)",
            category: SensorCategory.Throughput, unit: "MB/s",
            baselineMean: 4, baselineNoise: 1.2,
            totalMinutes: totalMinutes,
            inject: idx => idx >= totalMinutes - 20 ? 180 : (double?)null,
            rng: rng);

        yield return BuildScenario(
            name: "GPU load (sustained + rhythmic, looks like a miner beacon)",
            category: SensorCategory.Load, unit: "%",
            baselineMean: 8, baselineNoise: 2,
            totalMinutes: totalMinutes,
            inject: idx =>
            {
                var windowStart = totalMinutes - 25;
                if (idx < windowStart) return null;
                var local = idx - windowStart;
                return 20 + 70 * Math.Sin(2 * Math.PI * local / 5.0);
            },
            rng: rng);
    }

    private static SyntheticScenario BuildScenario(
        string name, SensorCategory category, string unit,
        double baselineMean, double baselineNoise,
        int totalMinutes,
        Func<int, double?> inject,
        Random rng)
    {
        var now = DateTimeOffset.UtcNow;
        var start = now - TimeSpan.FromMinutes(totalMinutes);
        var samples = new List<TimeSeriesPoint>(totalMinutes + 1);
        for (var i = 0; i <= totalMinutes; i++)
        {
            var t = start + TimeSpan.FromMinutes(i);
            var injected = inject(i);
            var value = injected ?? baselineMean + (rng.NextDouble() - 0.5) * 2 * baselineNoise;
            samples.Add(new TimeSeriesPoint(t, value));
        }

        var sensor = new SensorMetadata(
            SensorId: "synthetic." + name,
            DeviceId: "synthetic-device",
            SystemId: "synthetic-system",
            Provider: "Synthetic",
            Category: category,
            Name: name,
            Unit: unit,
            HardwarePath: "synthetic://" + name);

        return new SyntheticScenario(sensor, samples);
    }
}

internal sealed record SyntheticScenario(
    SensorMetadata Sensor,
    IReadOnlyList<TimeSeriesPoint> Samples);
