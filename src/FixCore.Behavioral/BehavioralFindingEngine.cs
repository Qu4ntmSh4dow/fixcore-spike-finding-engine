using System.Globalization;

namespace FixCore.Behavioral;

/// Analyses one sensor's time series against its own recent history and
/// emits BehavioralFinding instances. Pure logic, no I/O.
///
/// Shape and discipline parallel FixCore.Core.StorageFindingEngine:
///   measurement in, findings out, non-diagnostic wording,
///   evidence-bounded confidence (ai-diagnosis-design.md).
///
/// Severity (uses the same IncidentSeverity enum as FixCore.Core.IncidentEngine)
/// is derived from three independent dimensions, all of which must agree on a
/// high score before the alert escalates to the red band:
///
///   Magnitude  — peak robust Z in the detection window.
///   Duration   — fraction of the detection window above NoticeZ.
///   Rhythm     — autocorrelation peak of the detection window.
///
/// Escalation rules (stepwise, so the UI can walk from grey through yellow to
/// steady red to flashing red):
///
///   • Baseline immature                                        → no finding
///   • peakZ  < NoticeZ                                         → no finding
///   • peakZ ≥ NoticeZ,  short burst, no rhythm                 → Info
///   • peakZ ≥ NoticeZ,  sustained ≥ 30%                        → Notice
///   • peakZ ≥ WarningZ, OR sustained ≥ 30%                     → Warning  (yellow)
///   • peakZ ≥ WarningZ, AND sustained ≥ 50%                    → High     (red steady)
///   • peakZ ≥ CriticalZ, sustained ≥ 50%, rhythm present       → Critical (red flashing)
public sealed class BehavioralFindingEngine : IBehavioralFindingEngine
{
    /// Marks this version of the engine as ready for the production build in
    /// FixCore. The flag is read by callers that gate RiskGo behind a feature
    /// switch; the long-run specification in BehavioralLongRunSpec.cs must
    /// stay green for this to remain true.
    public const bool IsReadyForProduction = true;

    /// Engine version string, bumped with each release that changes the
    /// detection behaviour or the escalation table.
    public const string Version = "1.0.0";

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

        var baselineValues = new List<double>(samples.Count);
        var detectSamples = new List<TimeSeriesPoint>(64);
        foreach (var s in samples)
        {
            if (s.Timestamp < baselineStart) continue;
            if (s.Timestamp >= detectStart) detectSamples.Add(s);
            else baselineValues.Add(s.Value);
        }

        // The learning phase: a thin baseline never produces an alert. The UI
        // can read this as "Learning" from the absence of any finding plus the
        // reader's own GetLocalSystemIdAsync/Sensor list.
        if (baselineValues.Count < opts.MinimumBaselineSamples || detectSamples.Count == 0)
            return Array.Empty<BehavioralFinding>();

        var baselineSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(baselineValues);
        var (median, mad, baselineCount) = RobustBaseline.Compute(baselineSpan);

        // Score each detection sample. Keep the peak for Evidence, track the
        // sustained fraction, and extract a raw value stream for rhythm.
        var detectValues = new double[detectSamples.Count];
        TimeSeriesPoint peak = detectSamples[0];
        double peakAbsZ = 0;
        int aboveNotice = 0;
        for (var i = 0; i < detectSamples.Count; i++)
        {
            var s = detectSamples[i];
            detectValues[i] = s.Value;
            var absZ = Math.Abs(RobustBaseline.RobustZ(s.Value, median, mad));
            if (absZ >= opts.NoticeZ) aboveNotice++;
            if (absZ > peakAbsZ)
            {
                peakAbsZ = absZ;
                peak = s;
            }
        }

        if (peakAbsZ < opts.NoticeZ) return Array.Empty<BehavioralFinding>();

        var sustainedFraction = (double)aboveNotice / detectSamples.Count;
        var rhythm = RobustBaseline.AutocorrelationPeak(detectValues);
        var severity = ClassifySeverity(peakAbsZ, sustainedFraction, rhythm, opts);

        // Confidence is bounded by baseline maturity and the combined evidence
        // strength across the three dimensions. We may never claim more
        // confidence than the evidence actually supports.
        var maturity = Math.Min(1.0, baselineCount / (double)opts.MinimumBaselineSamples);
        var magnitudeScore = Math.Min(1.0, (peakAbsZ - opts.NoticeZ) / (opts.CriticalZ - opts.NoticeZ));
        var durationScore = Math.Min(1.0, sustainedFraction / opts.SustainedFractionHigh);
        var rhythmScore = Math.Min(1.0, rhythm / opts.RhythmThreshold);
        var combined = 0.5 * magnitudeScore + 0.3 * durationScore + 0.2 * rhythmScore;
        var confidence = Math.Round(0.4 * maturity + 0.6 * combined, 2);

        var direction = peak.Value > median ? "above" : "below";
        var title = $"{sensor.Category} \"{sensor.Name}\" is {direction} its recent baseline.";
        var description =
            "FixCore detected a reading that is unusually far from this sensor's own recent history. " +
            "This is a behavioural observation, not a definitive hardware diagnosis.";
        var evidence = FormatEvidence(
            sensor, peak, median, mad, baselineCount,
            peakAbsZ, sustainedFraction, rhythm);

        return new[]
        {
            new BehavioralFinding(
                Id: Guid.NewGuid().ToString("N"),
                DeviceId: sensor.DeviceId,
                SensorId: sensor.SensorId,
                Severity: severity,
                Category: "BehaviouralAnomaly",
                Title: title,
                Description: description,
                Evidence: evidence,
                Confidence: confidence,
                TimestampUtc: peak.Timestamp),
        };
    }

    private static IncidentSeverity ClassifySeverity(
        double peakAbsZ,
        double sustainedFraction,
        double rhythm,
        BehavioralDetectionOptions opts)
    {
        var rhythmic = rhythm >= opts.RhythmThreshold;
        var sustainedHigh = sustainedFraction >= opts.SustainedFractionHigh;
        var sustainedWarn = sustainedFraction >= opts.SustainedFractionWarning;

        if (peakAbsZ >= opts.CriticalZ && sustainedHigh && rhythmic)
            return IncidentSeverity.Critical;

        if (peakAbsZ >= opts.WarningZ && sustainedHigh)
            return IncidentSeverity.High;

        if (peakAbsZ >= opts.WarningZ || sustainedWarn)
            return IncidentSeverity.Warning;

        if (sustainedWarn)
            return IncidentSeverity.Notice;

        return IncidentSeverity.Info;
    }

    private static string FormatEvidence(
        SensorMetadata sensor,
        TimeSeriesPoint peak,
        double median, double mad, int baselineCount,
        double peakAbsZ, double sustainedFraction, double rhythm)
    {
        var inv = CultureInfo.InvariantCulture;
        return string.Format(inv,
            "Peak {0:0.##} {1} at {2:O}; baseline median {3:0.##} {1}, MAD {4:0.##}, " +
            "{5} baseline samples. Magnitude z={6:0.##}; sustained {7:P0} of window; " +
            "rhythm {8:0.##}.",
            peak.Value, sensor.Unit, peak.Timestamp,
            median, mad, baselineCount,
            peakAbsZ, sustainedFraction, rhythm);
    }
}
