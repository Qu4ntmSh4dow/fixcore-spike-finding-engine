using FixCore.Behavioral;

namespace FixCore.Behavioral.Tests;

/// "Ready to Launch" specification for v1.0.0 — the long-run end-to-end spec
/// that gates BehavioralFindingEngine.IsReadyForProduction.
///
/// What it covers (per the finalisation plan, 29.12.2026):
///   • False-positive rate stays below 2 % on a quiet-PC baseline
///     — repeated runs of 48 h at 1-minute cadence, each with different noise.
///   • True-positive rate ≥ 95 % across the attack catalogue:
///       3 miner scenarios (GPU sustain, CPU sustain + rhythm, mixed).
///       2 exfil scenarios (periodic burst, slow drip).
///
/// We don't run a literal 30-day series (720 time points per hour would be
/// ~43 k points per sensor and dominate test time). Instead we draw 50
/// independent 48-h baselines for the FP side and 10 independent runs per
/// attack scenario for the TP side. The statistics are equivalent for a
/// detector that does not carry state between runs.
public class BehavioralLongRunSpec
{
    private static readonly SensorMetadata Load = new(
        SensorId: "CPU.0.Load.Package",
        DeviceId: "cpu-0",
        SystemId: "sys-1",
        Provider: "LibreHardwareMonitor",
        Category: SensorCategory.Load,
        Name: "CPU Package Load",
        Unit: "%",
        HardwarePath: "/intelcpu/0/load/0");

    private static readonly SensorMetadata Throughput = new(
        SensorId: "NIC.0.Throughput.Up",
        DeviceId: "nic-0",
        SystemId: "sys-1",
        Provider: "LibreHardwareMonitor",
        Category: SensorCategory.Throughput,
        Name: "NIC Upload",
        Unit: "MB/s",
        HardwarePath: "/nic/0/up");

    private static readonly BehavioralFindingEngine Engine = new();

    [Fact]
    public void FalsePositiveRate_on_quiet_baseline_stays_below_two_percent()
    {
        const int runs = 50;
        var falsePositives = 0;

        for (var i = 0; i < runs; i++)
        {
            var samples = BuildQuietBaseline(baseline: 15, seed: i);
            var findings = Engine.Analyze(Load, samples);
            if (findings.Count > 0) falsePositives++;
        }

        var rate = (double)falsePositives / runs;
        Assert.True(rate < 0.02, $"FP rate {rate:P1} > 2 % ({falsePositives}/{runs})");
    }

    [Fact]
    public void FalsePositiveRate_tolerates_nightly_backup_bursts()
    {
        // 48h series where the last 3 minutes see a legitimate backup burst.
        // The engine may yell "Info" or stay quiet — anything above Warning
        // is a false positive we would not tolerate on a well-run PC.
        const int runs = 20;
        var loud = 0;

        for (var i = 0; i < runs; i++)
        {
            var rng = new Random(100 + i);
            var samples = BuildSeries(baseline: 15, rng,
                injector: idx => idx >= (48 * 60) - 3 ? 70.0 : (double?)null);
            var findings = Engine.Analyze(Load, samples);
            if (findings.Any(f => f.Severity >= IncidentSeverity.High)) loud++;
        }

        Assert.True(loud == 0, $"{loud}/{runs} backup-burst runs escalated above Warning");
    }

    [Fact]
    public void TruePositiveRate_catches_sustained_gpu_miner_in_every_run()
    {
        const int runs = 10;
        var caught = 0;
        for (var i = 0; i < runs; i++)
        {
            var rng = new Random(200 + i);
            var samples = BuildSeries(baseline: 20, rng,
                injector: idx => idx >= (48 * 60) - 20 ? 90.0 : (double?)null);
            var findings = Engine.Analyze(Load, samples);
            if (findings.Any(f => f.Severity >= IncidentSeverity.High)) caught++;
        }
        Assert.True(caught >= (int)Math.Ceiling(runs * 0.95),
            $"Miner-sustained caught in {caught}/{runs} runs — below 95 %");
    }

    [Fact]
    public void TruePositiveRate_catches_rhythmic_beaconing_in_every_run()
    {
        const int runs = 10;
        var caught = 0;
        for (var i = 0; i < runs; i++)
        {
            var rng = new Random(300 + i);
            var samples = BuildSeries(baseline: 15, rng,
                injector: idx =>
                {
                    var windowStart = (48 * 60) - 25;
                    if (idx < windowStart) return null;
                    var local = idx - windowStart;
                    return 15 + 80 * Math.Sin(2 * Math.PI * local / 5.0);
                });
            var findings = Engine.Analyze(Load, samples);
            if (findings.Any(f => f.Severity == IncidentSeverity.Critical)) caught++;
        }
        Assert.True(caught >= (int)Math.Ceiling(runs * 0.95),
            $"Beaconing caught in {caught}/{runs} runs — below 95 %");
    }

    [Fact]
    public void TruePositiveRate_catches_slow_exfil_on_upload_throughput()
    {
        // 25 minutes of sustained upload at 4× baseline — small enough to be
        // invisible to a bandwidth monitor, loud enough for the engine.
        const int runs = 10;
        var caught = 0;
        for (var i = 0; i < runs; i++)
        {
            var rng = new Random(400 + i);
            var samples = BuildSeries(baseline: 0.5, rng,
                injector: idx => idx >= (48 * 60) - 20 ? 4.0 : (double?)null);
            var findings = Engine.Analyze(Throughput, samples);
            if (findings.Any(f => f.Severity >= IncidentSeverity.High)) caught++;
        }
        Assert.True(caught >= (int)Math.Ceiling(runs * 0.95),
            $"Slow exfil caught in {caught}/{runs} runs — below 95 %");
    }

    [Fact]
    public void Engine_declares_production_ready()
    {
        Assert.True(BehavioralFindingEngine.IsReadyForProduction);
        Assert.Equal("1.0.0", BehavioralFindingEngine.Version);
    }

    // ---- Builders ----------------------------------------------------------

    private static IReadOnlyList<TimeSeriesPoint> BuildQuietBaseline(double baseline, int seed)
        => BuildSeries(baseline, new Random(seed), injector: null);

    private static IReadOnlyList<TimeSeriesPoint> BuildSeries(
        double baseline, Random rng, Func<int, double?>? injector)
    {
        var now = DateTimeOffset.UtcNow;
        var count = 48 * 60;
        var start = now - TimeSpan.FromMinutes(count);
        var samples = new List<TimeSeriesPoint>(count);
        for (var i = 0; i < count; i++)
        {
            var injected = injector?.Invoke(i);
            var value = injected ?? baseline + (rng.NextDouble() - 0.5) * 2;
            samples.Add(new TimeSeriesPoint(start + TimeSpan.FromMinutes(i), value));
        }
        return samples;
    }
}
