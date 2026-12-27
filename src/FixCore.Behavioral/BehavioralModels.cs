namespace FixCore.Behavioral;

// ──────────────────────────────────────────────────────────────────────────────
//  The types in this region mirror FixCore.Core 1:1. They exist only so that
//  the spike builds standalone. At integration they are deleted and Core's
//  own types are used instead; every signature in the engine stays unchanged.
// ──────────────────────────────────────────────────────────────────────────────

public enum SensorCategory { Temperature, Load, Clock, Power, Voltage, Fan, Memory, Throughput, Other }

public sealed record SensorMetadata(
    string SensorId, string DeviceId, string SystemId, string Provider,
    SensorCategory Category, string Name, string Unit, string HardwarePath);

public sealed record TimeSeriesPoint(DateTimeOffset Timestamp, double Value);

/// Copied verbatim from FixCore.Core.IncidentEngine.cs. Five-level stepwise
/// escalation: Info, Notice (green/white), Warning (yellow), High (red steady),
/// Critical (red flashing — reserved for sustained, rhythmic, high-magnitude).
public enum IncidentSeverity { Info, Notice, Warning, High, Critical }

// ──────────────────────────────────────────────────────────────────────────────
//  Behavioral-specific types. Stay in the namespace post-integration.
// ──────────────────────────────────────────────────────────────────────────────

/// Mirrors FixCore.Core.StorageFinding's shape, with two additions that are
/// specific to behavioural findings:
///   - SensorId: a behavioural finding is always about a single sensor.
///   - Confidence: behavioural detection is statistical; confidence is
///     bounded by baseline maturity so a thin baseline can never produce a
///     confident finding (see docs/ai-diagnosis-design.md).
public sealed record BehavioralFinding(
    string Id,
    string DeviceId,
    string SensorId,
    IncidentSeverity Severity,
    string Category,
    string Title,
    string Description,
    string Evidence,
    double Confidence,
    DateTimeOffset TimestampUtc);

/// Caller may override the detector thresholds; all defaults are conservative.
///
/// The engine combines three dimensions:
///   • Magnitude   — robust Z of the peak reading in the detection window.
///   • Duration    — fraction of the detection window above NoticeZ.
///   • Rhythm      — autocorrelation peak of the detection window.
///
/// Severity escalates stepwise with the combination (see
/// BehavioralFindingEngine.Analyze).
public sealed record BehavioralDetectionOptions(
    TimeSpan BaselineWindow,
    TimeSpan DetectionWindow,
    double NoticeZ,
    double WarningZ,
    double CriticalZ,
    int MinimumBaselineSamples,
    double SustainedFractionWarning,
    double SustainedFractionHigh,
    double RhythmThreshold)
{
    public static readonly BehavioralDetectionOptions Default = new(
        BaselineWindow: TimeSpan.FromHours(48),
        DetectionWindow: TimeSpan.FromMinutes(30),
        NoticeZ: 2.5,
        WarningZ: 3.5,
        CriticalZ: 5.0,
        MinimumBaselineSamples: 600,
        SustainedFractionWarning: 0.3,
        SustainedFractionHigh: 0.5,
        RhythmThreshold: 0.5);
}

/// SensorCategories most informative for malware / behaviour-change detection:
/// cryptominers, ransomware write bursts, exfiltration, dormant RATs that
/// still move the needle on load, throughput, memory, or power.
public static class BehavioralSensorFilter
{
    public static readonly IReadOnlySet<SensorCategory> MalwareRelevant =
        new HashSet<SensorCategory>
        {
            SensorCategory.Load,
            SensorCategory.Throughput,
            SensorCategory.Memory,
            SensorCategory.Power,
            SensorCategory.Temperature,
        };
}
