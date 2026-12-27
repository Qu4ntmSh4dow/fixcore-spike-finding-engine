namespace FixCore.Behavioral;

/// Stable identity of a FixCore sensor. Matches the Sensors table shape.
public sealed record BehavioralSensorDescriptor(
    string SystemId,
    string DeviceId,
    string SensorId,
    string Provider,
    string Category,
    string Name,
    string Unit);

/// One reading of one sensor at one point in time.
public sealed record BehavioralSample(DateTimeOffset TimestampUtc, double Value);

/// A behavioral anomaly found by comparing a sensor against its own history.
/// Deliberately parallel to StorageFinding so the UI/UX stay coherent.
/// Severity and confidence are expressed only to the extent the evidence supports them.
public sealed record BehavioralFinding(
    string Id,
    string SystemId,
    string DeviceId,
    string SensorId,
    BehavioralFindingSeverity Severity,
    string Category,
    string Title,
    string Description,
    string Evidence,
    double Confidence,
    DateTimeOffset TimestampUtc);

public enum BehavioralFindingSeverity { Notice, Warning, Critical }

/// Caller can override the detector thresholds. All defaults are conservative.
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
