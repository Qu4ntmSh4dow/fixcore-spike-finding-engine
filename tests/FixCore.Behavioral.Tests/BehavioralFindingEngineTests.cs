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
        var samples = Build24hSeries(baseline: 15, rng: new Random(1), injector: null);
        var findings = Engine.Analyze(Sensor, samples);
        Assert.Empty(findings);
    }

    [Fact]
    public void Large_recent_spike_emits_at_least_a_warning()
    {
        var samples = Build24hSeries(
            baseline: 15,
            rng: new Random(1),
            injector: idx => idx >= 24 * 60 - 3 ? 95.0 : (double?)null);

        var findings = Engine.Analyze(Sensor, samples);
        var finding = Assert.Single(findings);

        Assert.True(finding.Severity >= BehavioralFindingSeverity.Warning,
            $"expected Warning or Critical, got {finding.Severity}");
        Assert.InRange(finding.Confidence, 0.0, 1.0);
        Assert.Equal(Sensor.SensorId, finding.SensorId);
        Assert.Equal(Sensor.DeviceId, finding.DeviceId);
        Assert.Contains("baseline", finding.Evidence);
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
        var samples = Build24hSeries(
            baseline: 80,
            rng: new Random(1),
            injector: idx => idx >= 24 * 60 - 3 ? 2.0 : (double?)null);

        var findings = Engine.Analyze(Sensor, samples);
        var finding = Assert.Single(findings);
        Assert.Contains("below", finding.Title);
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

    // 24 h at 1-minute cadence; `injector` may replace selected samples.
    private static IReadOnlyList<TimeSeriesPoint> Build24hSeries(
        double baseline, Random rng, Func<int, double?>? injector)
    {
        var now = DateTimeOffset.UtcNow;
        var start = now - TimeSpan.FromHours(24);
        var count = 24 * 60;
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
