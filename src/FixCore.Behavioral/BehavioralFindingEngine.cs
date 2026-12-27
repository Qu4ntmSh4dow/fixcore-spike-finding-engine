using System.Globalization;

namespace FixCore.Behavioral;

/// Analyses one sensor's time series against its own recent history
/// and emits BehavioralFinding instances. Pure logic, no I/O.
/// Modelled after StorageFindingEngine: measurement in, findings out,
/// explicit non-diagnostic wording.
public sealed class BehavioralFindingEngine : IBehavioralFindingEngine
{
    public IReadOnlyList<BehavioralFinding> Analyze(
        BehavioralSensorDescriptor sensor,
        IReadOnlyList<BehavioralSample> samples,
        BehavioralDetectionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sensor);
        ArgumentNullException.ThrowIfNull(samples);

        var opts = options ?? BehavioralDetectionOptions.Default;
        if (samples.Count == 0) return Array.Empty<BehavioralFinding>();

        var now = samples[^1].TimestampUtc;
        var baselineStart = now - opts.BaselineWindow;
        var detectStart = now - opts.DetectionWindow;

        // Split samples into baseline (older) and detection (newest) sets.
        // Detection samples are excluded from the baseline so a sustained
        // anomaly does not silently become the new normal.
        var baselineValues = new List<double>(samples.Count);
        var detectSamples = new List<BehavioralSample>(16);
        foreach (var s in samples)
        {
            if (s.TimestampUtc < baselineStart) continue;
            if (s.TimestampUtc >= detectStart) detectSamples.Add(s);
            else baselineValues.Add(s.Value);
        }

        if (baselineValues.Count < opts.MinimumBaselineSamples || detectSamples.Count == 0)
            return Array.Empty<BehavioralFinding>();

        var (median, mad, count) = RobustBaseline.Compute(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(baselineValues));

        // Peak of the detection window only — one finding per sensor per analysis.
        BehavioralSample peak = detectSamples[0];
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

        // Confidence is bounded by baseline maturity, exactly as FixCore's
        // ai-diagnosis-design requires: we may not increase confidence
        // beyond what the evidence supports.
        var maturity = Math.Min(1.0, count / 600.0); // 600 ≈ 10 min at 1 Hz
        var strength = Math.Min(1.0, (peakAbsZ - opts.NoticeZ) / (opts.CriticalZ - opts.NoticeZ));
        var confidence = Math.Round(0.4 * maturity + 0.6 * strength, 2);

        var direction = peak.Value > median ? "above" : "below";
        var title = $"{sensor.Category} \"{sensor.Name}\" is {direction} its recent baseline.";
        var description =
            "FixCore detected a reading that is unusually far from this sensor's own recent history. " +
            "This is a behavioural observation, not a definitive hardware diagnosis.";
        var evidence = FormatEvidence(sensor, peak, median, mad, count);

        var finding = new BehavioralFinding(
            Id: Guid.NewGuid().ToString("N"),
            SystemId: sensor.SystemId,
            DeviceId: sensor.DeviceId,
            SensorId: sensor.SensorId,
            Severity: severity.Value,
            Category: "BehaviouralAnomaly",
            Title: title,
            Description: description,
            Evidence: evidence,
            Confidence: confidence,
            TimestampUtc: peak.TimestampUtc);

        return new[] { finding };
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
        BehavioralSensorDescriptor sensor,
        BehavioralSample peak,
        double median,
        double mad,
        int baselineCount)
    {
        var inv = CultureInfo.InvariantCulture;
        return string.Format(inv,
            "Peak {0:0.##} {1} at {2:O}; baseline median {3:0.##} {1}, MAD {4:0.##}, " +
            "{5} baseline samples.",
            peak.Value, sensor.Unit, peak.TimestampUtc, median, mad, baselineCount);
    }
}
