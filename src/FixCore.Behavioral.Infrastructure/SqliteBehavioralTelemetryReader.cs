using FixCore.Behavioral;
using Microsoft.Data.Sqlite;

namespace FixCore.Behavioral.Infrastructure;

/// Read-only adapter against the schema FixCore already writes
/// (see SqliteFixCoreRepository.InitializeAsync): Sensors + SensorSamples.
/// Opens the DB with Mode=ReadOnly so a running FixCore installation is
/// never disturbed, and so this spike cannot violate the AGENTS.md rule
/// against modifying operational state. On integration this type goes
/// away entirely and the engine calls SqliteFixCoreRepository directly.
public sealed class SqliteBehavioralTelemetryReader : IBehavioralTelemetryReader
{
    public string DatabasePath { get; }
    private string ConnectionString =>
        $"Data Source={DatabasePath};Mode=ReadOnly;Cache=Shared";

    public SqliteBehavioralTelemetryReader(string? databasePath = null)
    {
        DatabasePath = databasePath ?? DefaultDatabasePath();
    }

    public static string DefaultDatabasePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FixCore", "data", "fixcore.db");

    public async Task<IReadOnlyList<SensorMetadata>> ListSensorsAsync(
        string systemId, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        var command = connection.CreateCommand();
        command.CommandText =
            "SELECT SensorId, DeviceId, Provider, Category, Name, Unit, HardwarePath " +
            "FROM Sensors WHERE SystemId = $system ORDER BY SensorId";
        command.Parameters.AddWithValue("$system", systemId);

        var result = new List<SensorMetadata>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new SensorMetadata(
                SensorId: reader.GetString(0),
                DeviceId: reader.GetString(1),
                SystemId: systemId,
                Provider: reader.GetString(2),
                Category: ParseCategory(reader.GetString(3)),
                Name: reader.GetString(4),
                Unit: reader.GetString(5),
                HardwarePath: reader.GetString(6)));
        }
        return result;
    }

    public async Task<IReadOnlyList<TimeSeriesPoint>> GetTimeSeriesAsync(
        string systemId, string sensorId,
        DateTimeOffset fromUtc, DateTimeOffset toUtc,
        int maximumPoints = 10000, CancellationToken cancellationToken = default)
    {
        if (maximumPoints <= 0) throw new ArgumentOutOfRangeException(nameof(maximumPoints));

        await using var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        var command = connection.CreateCommand();
        command.CommandText =
            "SELECT Timestamp, Value FROM SensorSamples " +
            "WHERE SystemId = $system AND SensorId = $sensor " +
            "AND Timestamp >= $from AND Timestamp <= $to " +
            "ORDER BY Timestamp ASC LIMIT $limit";
        command.Parameters.AddWithValue("$system", systemId);
        command.Parameters.AddWithValue("$sensor", sensorId);
        command.Parameters.AddWithValue("$from", fromUtc.ToString("O"));
        command.Parameters.AddWithValue("$to", toUtc.ToString("O"));
        command.Parameters.AddWithValue("$limit", maximumPoints);

        var samples = new List<TimeSeriesPoint>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            samples.Add(new TimeSeriesPoint(
                DateTimeOffset.Parse(reader.GetString(0)),
                reader.GetDouble(1)));
        }
        return samples;
    }

    public async Task<string?> GetLocalSystemIdAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        var command = connection.CreateCommand();
        command.CommandText =
            "SELECT Id FROM Systems ORDER BY LastSeenUtc DESC LIMIT 1";
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result as string;
    }

    private static SensorCategory ParseCategory(string raw) =>
        Enum.TryParse<SensorCategory>(raw, ignoreCase: true, out var parsed)
            ? parsed
            : SensorCategory.Other;
}
