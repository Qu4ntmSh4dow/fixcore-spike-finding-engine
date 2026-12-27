using System.Globalization;

namespace FixCore.Behavioral;

/// Analyses one sensor's time series against its own recent history and
/// emits BehavioralFinding instances. Pure logic, no I/O.
///
/// Shape and discipline parallel FixCore.Core.StorageFindingEngine:
///   - measurement in, findings out
///   - explicit non-diagnostic wording
///   - evidence-bounded confidence (ai-diagnosis-design.md)
public sealed class BehavioralFindingEngine : IBehavioralFindingEngine
{
    public IReadOnlyList<BehavioralFinding> Analyze(
        SensorMetadata sensor,
        IReadOnlyList<TimeSeriesPoint> samples,
        BehavioralDetectionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sensor);
        ArgumentNullException.ThrowIfNull(samples);

        var opts = options ?? BehavioralDetectionOptions.Default;
        if (samples.Count == 0) return Array.Empty<BehavioralFinding>();

        var now = samples[^1].Timestamp;
        var baselineStart = now - opts.BaselineWindow;
        var detectStart = now - opts.DetectionWindow;

        // Split samples into baseline (older) and detection (newest) sets.
        // Detection samples are excluded from the baseline so a sustained
        // anomaly does not silently become the new normal.
        var baselineValues = new List<double>(samples.Count);
        var detectSamples = new List<TimeSeriesPoint>(16);
        foreach (var s in samples)
        {
            if (s.Timestamp < baselineStart) continue;
            if (s.Timestamp >= detectStart) detectSamples.Add(s);
            else baselineValues.Add(s.Value);
        }

        if (baselineValues.Count < opts.MinimumBaselineSamples || detectSamples.Count == 0)
            return Array.Empty<BehavioralFinding>();

        var (median, mad, count) = RobustBaseline.Compute(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(baselineValues));

        TimeSeriesPoint peak = detectSamples[0];
        double peakAbsZ = 0;
        foreach (var s in detectSamples)
        {
            var z = Math.Abs(RobustBaseline.RobustZ(s.Value, median, mad));
            if (z <= peakAbsZ) continue;
            peakAbsZ = z;
            peak = s;
        }

        var severity = ClassifySeverity(peakAbsZ, opts);
        if (severity is null) return Array.Empty<BehavioralFinding>();

        // Confidence is bounded by baseline maturity (how much evidence
        // we actually have) and by strength (how far above threshold).
        var maturity = Math.Min(1.0, count / 600.0); // 600 samples ≈ 10 min at 1 Hz
        var strength = Math.Min(1.0, (peakAbsZ - opts.NoticeZ) / (opts.CriticalZ - opts.NoticeZ));
        var confidence = Math.Round(0.4 * maturity + 0.6 * strength, 2);

        var direction = peak.Value > median ? "above" : "below";
        var title = $"{sensor.Category} \"{sensor.Name}\" is {direction} its recent baseline.";
        var description =
            "FixCore detected a reading that is unusually far from this sensor's own recent history. " +
            "This is a behavioural observation, not a definitive hardware diagnosis.";
        var evidence = FormatEvidence(sensor, peak, median, mad, count);

        return new[]
        {
            new BehavioralFinding(
                Id: Guid.NewGuid().ToString("N"),
                DeviceId: sensor.DeviceId,
                SensorId: sensor.SensorId,
                Severity: severity.Value,
                Category: "BehaviouralAnomaly",
                Title: title,
                Description: description,
                Evidence: evidence,
                Confidence: confidence,
                TimestampUtc: peak.Timestamp),
        };
    }

    private static BehavioralFindingSeverity? ClassifySeverity(
        double absZ, BehavioralDetectionOptions opts)
    {
        if (absZ >= opts.CriticalZ) return BehavioralFindingSeverity.Critical;
        if (absZ >= opts.WarningZ) return BehavioralFindingSeverity.Warning;
        if (absZ >= opts.NoticeZ) return BehavioralFindingSeverity.Notice;
        return null;
    }

    private static string FormatEvidence(
        SensorMetadata sensor,
        TimeSeriesPoint peak,
        double median,
        double mad,
        int baselineCount)
    {
        var inv = CultureInfo.InvariantCulture;
        return string.Format(inv,
            "Peak {0:0.##} {1} at {2:O}; baseline median {3:0.##} {1}, MAD {4:0.##}, " +
            "{5} baseline samples.",
            peak.Value, sensor.Unit, peak.Timestamp, median, mad, baselineCount);
    }
}
