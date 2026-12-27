using FixCore.Behavioral;

namespace FixCore.Behavioral.Tests;

public class BehavioralFindingEngineTests
{
    private static readonly SensorMetadata Sensor = new(
        SensorId: "CPU.0.Load.Package",
        DeviceId: "cpu-0",
        SystemId: "sys-1",
        Provider: "LibreHardwareMonitor",
        Category: SensorCategory.Load,
        Name: "CPU Package Load",
        Unit: "%",
        HardwarePath: "/intelcpu/0/load/0");

    private static readonly BehavioralFindingEngine Engine = new();

    [Fact]
    public void Quiet_sensor_emits_no_findings()
    {
        var samples = BuildSeries(baseline: 15, rng: new Random(1), injector: null);
        var findings = Engine.Analyze(Sensor, samples);
        Assert.Empty(findings);
    }

    [Fact]
    public void Short_spike_is_warning_at_most()
    {
        // One 1-minute spike at the very end: high magnitude, but the sustained
        // fraction of the 30-minute detection window is tiny (~3%).
        var samples = BuildSeries(
            baseline: 15,
            rng: new Random(1),
            injector: idx => idx >= (48 * 60) - 1 ? 95.0 : (double?)null);

        var findings = Engine.Analyze(Sensor, samples);
        var finding = Assert.Single(findings);
        Assert.True(finding.Severity <= IncidentSeverity.Warning,
            $"expected Warning or lower, got {finding.Severity}");
    }

    [Fact]
    public void Sustained_strong_anomaly_escalates_to_High()
    {
        // The last 20 minutes of the 30-minute detection window are elevated —
        // that is ≥50% of the window, so we expect High.
        var samples = BuildSeries(
            baseline: 15,
            rng: new Random(1),
            injector: idx => idx >= (48 * 60) - 20 ? 90.0 : (double?)null);

        var findings = Engine.Analyze(Sensor, samples);
        var finding = Assert.Single(findings);
        Assert.True(finding.Severity >= IncidentSeverity.High,
            $"expected High or Critical, got {finding.Severity}");
    }

    [Fact]
    public void Sustained_strong_rhythmic_anomaly_escalates_to_Critical()
    {
        // The last 25 minutes of the 30-minute detection window carry a strong,
        // periodic signal: all three dimensions light up, we expect Critical.
        var samples = BuildSeries(
            baseline: 15,
            rng: new Random(1),
            injector: idx =>
            {
                var windowStart = (48 * 60) - 25;
                if (idx < windowStart) return null;
                var local = idx - windowStart;
                // period 5 minutes, strong oscillation 15 ± 80
                return 15 + 80 * Math.Sin(2 * Math.PI * local / 5.0);
            });

        var findings = Engine.Analyze(Sensor, samples);
        var finding = Assert.Single(findings);
        Assert.Equal(IncidentSeverity.Critical, finding.Severity);
        Assert.True(finding.Confidence >= 0.8,
            $"expected high confidence, got {finding.Confidence}");
    }

    [Fact]
    public void Insufficient_baseline_emits_no_findings_even_with_spike()
    {
        var now = DateTimeOffset.UtcNow;
        var samples = new List<TimeSeriesPoint>();
        for (var i = 0; i < 10; i++)
            samples.Add(new TimeSeriesPoint(now - TimeSpan.FromMinutes(30 + i), 15));
        samples.Add(new TimeSeriesPoint(now, 95));

        var findings = Engine.Analyze(Sensor, samples);
        Assert.Empty(findings);
    }

    [Fact]
    public void Empty_samples_do_not_throw()
    {
        var findings = Engine.Analyze(Sensor, Array.Empty<TimeSeriesPoint>());
        Assert.Empty(findings);
    }

    [Fact]
    public void Direction_is_reflected_in_title()
    {
        var samples = BuildSeries(
            baseline: 80,
            rng: new Random(1),
            injector: idx => idx >= (48 * 60) - 3 ? 2.0 : (double?)null);

        var findings = Engine.Analyze(Sensor, samples);
        var finding = Assert.Single(findings);
        Assert.Contains("below", finding.Title);
    }

    [Fact]
    public void Evidence_includes_magnitude_duration_and_rhythm()
    {
        var samples = BuildSeries(
            baseline: 15,
            rng: new Random(1),
            injector: idx => idx >= (48 * 60) - 20 ? 90.0 : (double?)null);

        var finding = Engine.Analyze(Sensor, samples).Single();
        Assert.Contains("Magnitude", finding.Evidence);
        Assert.Contains("sustained", finding.Evidence);
        Assert.Contains("rhythm", finding.Evidence);
    }

    [Fact]
    public void Malware_relevant_filter_covers_the_canonical_four_plus_temperature()
    {
        Assert.Contains(SensorCategory.Load, BehavioralSensorFilter.MalwareRelevant);
        Assert.Contains(SensorCategory.Throughput, BehavioralSensorFilter.MalwareRelevant);
        Assert.Contains(SensorCategory.Memory, BehavioralSensorFilter.MalwareRelevant);
        Assert.Contains(SensorCategory.Power, BehavioralSensorFilter.MalwareRelevant);
        Assert.Contains(SensorCategory.Temperature, BehavioralSensorFilter.MalwareRelevant);
        Assert.DoesNotContain(SensorCategory.Clock, BehavioralSensorFilter.MalwareRelevant);
    }

    // 48 h at 1-minute cadence, matching the Default options' BaselineWindow.
    private static IReadOnlyList<TimeSeriesPoint> BuildSeries(
        double baseline, Random rng, Func<int, double?>? injector)
    {
        var now = DateTimeOffset.UtcNow;
        var count = 48 * 60;
        var start = now - TimeSpan.FromMinutes(count);
        var samples = new List<TimeSeriesPoint>(count);
        for (var i = 0; i < count; i++)
        {
            var t = start + TimeSpan.FromMinutes(i);
            var injected = injector?.Invoke(i);
            var value = injected ?? baseline + (rng.NextDouble() - 0.5) * 2;
            samples.Add(new TimeSeriesPoint(t, value));
        }
        return samples;
    }
}
