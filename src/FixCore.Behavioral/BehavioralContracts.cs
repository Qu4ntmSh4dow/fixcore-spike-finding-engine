namespace FixCore.Behavioral;

/// Read-only access to the time series FixCore already collects.
/// Returns FixCore.Core-shaped TimeSeriesPoint and SensorMetadata, so at
/// integration this entire interface collapses to a direct call into
/// SqliteFixCoreRepository.GetTimeSeriesAsync.
public interface IBehavioralTelemetryReader
{
    Task<IReadOnlyList<SensorMetadata>> ListSensorsAsync(
        string systemId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TimeSeriesPoint>> GetTimeSeriesAsync(
        string systemId,
        string sensorId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int maximumPoints = 10000,
        CancellationToken cancellationToken = default);
}

/// Pure-logic entry point in the spirit of StorageFindingEngine.Analyze:
/// measurements in, findings out, no I/O.
public interface IBehavioralFindingEngine
{
    IReadOnlyList<BehavioralFinding> Analyze(
        SensorMetadata sensor,
        IReadOnlyList<TimeSeriesPoint> samples,
        BehavioralDetectionOptions? options = null);
}
