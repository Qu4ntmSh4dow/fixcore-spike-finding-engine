namespace FixCore.Behavioral;

/// Read-only access to the time series FixCore already collects.
/// Mirrors the shape of IFixCoreRepository.GetTimeSeriesAsync so that this
/// engine can be rewired to the existing SqliteFixCoreRepository without
/// changing a line of consumer code.
public interface IBehavioralTelemetryReader
{
    Task<IReadOnlyList<BehavioralSensorDescriptor>> ListSensorsAsync(
        string systemId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BehavioralSample>> GetTimeSeriesAsync(
        string systemId,
        string sensorId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int maximumPoints = 10000,
        CancellationToken cancellationToken = default);
}

/// Pure-logic entry point. Takes samples in, returns findings. No I/O.
public interface IBehavioralFindingEngine
{
    IReadOnlyList<BehavioralFinding> Analyze(
        BehavioralSensorDescriptor sensor,
        IReadOnlyList<BehavioralSample> samples,
        BehavioralDetectionOptions? options = null);
}
