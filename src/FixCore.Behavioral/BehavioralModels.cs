namespace FixCore.Behavioral;

/// Mirrors FixCore.Core.SensorCategory so the engine speaks the same
/// vocabulary. At integration this record is dropped and the Core enum
/// is used directly.
public enum SensorCategory { Temperature, Load, Clock, Power, Voltage, Fan, Memory, Throughput, Other }

/// Mirrors FixCore.Core.SensorMetadata. At integration this record is
/// dropped and Core's own type is used instead; signatures stay unchanged.
public sealed record SensorMetadata(
    string SensorId, string DeviceId, string SystemId, string Provider,
    SensorCategory Category, string Name, string Unit, string HardwarePath);

/// Mirrors FixCore.Core.TimeSeriesPoint. Dropped at integration.
public sealed record TimeSeriesPoint(DateTimeOffset Timestamp, double Value);

/// Severity levels match FixCore.Core.StorageFindingSeverity exactly, so
/// the UI can show behavioural findings beside storage ones without a
/// mapping layer.
public enum BehavioralFindingSeverity { Notice, Warning, Critical }

/// Shape parallel to FixCore.Core.StorageFinding, with two additions that
/// are specific to behavioural findings:
///   - SensorId: a behavioural finding is always about a single sensor.
///   - Confidence: behavioural detection is statistical. Confidence is
///     bounded by baseline maturity so a thin baseline can never produce
///     a confident finding (see ai-diagnosis-design.md).
public sealed record BehavioralFinding(
    string Id,
    string DeviceId,
    string SensorId,
    BehavioralFindingSeverity Severity,
    string Category,
    string Title,
    string Description,
    string Evidence,
    double Confidence,
    DateTimeOffset TimestampUtc);

/// Caller may override the detector thresholds; all defaults are conservative.
public sealed record BehavioralDetectionOptions(
    TimeSpan BaselineWindow,
    TimeSpan DetectionWindow,
    double NoticeZ,
    double WarningZ,
    double CriticalZ,
    int MinimumBaselineSamples)
{
    public static readonly BehavioralDetectionOptions Default = new(
        BaselineWindow: TimeSpan.FromHours(24),
        DetectionWindow: TimeSpan.FromMinutes(10),
        NoticeZ: 2.5,
        WarningZ: 3.5,
        CriticalZ: 5.0,
        MinimumBaselineSamples: 60);
}

/// SensorCategories that are most informative for malware/behaviour-change
/// detection (cryptominers, ransomware write bursts, exfiltration, dormant
/// RATs that still move the needle on load or network). The demo CLI uses
/// this to pre-filter; the engine itself scores any sensor it is handed.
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
