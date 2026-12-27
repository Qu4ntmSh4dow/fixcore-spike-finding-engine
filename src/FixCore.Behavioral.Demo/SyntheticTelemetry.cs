using FixCore.Behavioral;

namespace FixCore.Behavioral.Demo;

/// Fallback telemetry so the engine can be demonstrated on a machine
/// that has not been running FixCore yet. Three deliberate scenarios:
///   1. Quiet CPU with a brief spike in the last few minutes → Warning/Critical.
///   2. Quiet GPU temp, no anomaly                            → nothing.
///   3. Disk-write burst in the last few minutes              → Warning/Critical.
internal static class SyntheticTelemetry
{
    public static IEnumerable<SyntheticScenario> Scenarios()
    {
        var rng = new Random(42);
        var totalMinutes = 24 * 60;
        var spikeStart = totalMinutes - 5; // last 5 samples are the anomaly

        yield return BuildScenario(
            name: "CPU package load (synthetic)",
            category: "Load",
            unit: "%",
            baselineMean: 12,
            baselineNoise: 4,
            inject: idx => idx >= spikeStart ? 94 : (double?)null,
            rng: rng);

        yield return BuildScenario(
            name: "GPU temperature (synthetic)",
            category: "Temperature",
            unit: "°C",
            baselineMean: 42,
            baselineNoise: 1.5,
            inject: _ => null,
            rng: rng);

        yield return BuildScenario(
            name: "Disk C: write throughput (synthetic)",
            category: "Throughput",
            unit: "MB/s",
            baselineMean: 4,
            baselineNoise: 1.2,
            inject: idx => idx >= spikeStart ? 180 : (double?)null,
            rng: rng);
    }

    private static SyntheticScenario BuildScenario(
        string name, string category, string unit,
        double baselineMean, double baselineNoise,
        Func<int, double?> inject,
        Random rng)
    {
        var now = DateTimeOffset.UtcNow;
        var totalMinutes = 24 * 60;
        var start = now - TimeSpan.FromMinutes(totalMinutes);
        var samples = new List<BehavioralSample>(totalMinutes + 1);
        for (var i = 0; i <= totalMinutes; i++)
        {
            var t = start + TimeSpan.FromMinutes(i);
            var injected = inject(i);
            var value = injected ?? baselineMean + (rng.NextDouble() - 0.5) * 2 * baselineNoise;
            samples.Add(new BehavioralSample(t, value));
        }

        var sensor = new BehavioralSensorDescriptor(
            SystemId: "synthetic-system",
            DeviceId: "synthetic-device",
            SensorId: "synthetic." + name,
            Provider: "Synthetic",
            Category: category,
            Name: name,
            Unit: unit);

        return new SyntheticScenario(sensor, samples);
    }
}

internal sealed record SyntheticScenario(
    BehavioralSensorDescriptor Sensor,
    IReadOnlyList<BehavioralSample> Samples);
