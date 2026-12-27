# FixCore.Behavioral — Spike

A read-only behavioural-anomaly engine on top of the telemetry FixCore already
collects. This is a **proposal spike** to be shown and discussed, not a merged
feature. See "Integration path" below for how it drops into
`marcograbitzky/FixCore-Development` without rework.

## What it does

Reads the `Sensors` and `SensorSamples` tables of FixCore's own
`%LocalAppData%\FixCore\data\fixcore.db` (no new collection, no new providers)
and emits `BehavioralFinding` objects for sensors that are far from their own
recent baseline.

Uses FixCore's existing shapes end-to-end:

| FixCore.Core type        | Where the spike uses it |
|--------------------------|-------------------------|
| `TimeSeriesPoint`        | input to the engine, output of the reader |
| `SensorMetadata`         | sensor identity carried through the engine |
| `SensorCategory`         | pre-filter to malware-relevant categories |
| shape of `StorageFinding`| mirrored by `BehavioralFinding` |
| level set of `StorageFindingSeverity` | mirrored by `BehavioralFindingSeverity` |

The engine follows the rules in FixCore's `AGENTS.md` and
`docs/ai-diagnosis-design.md`:

- It **does not invent causes or defects.** Findings describe the observation
  ("this sensor sits far from its own recent baseline"), not a diagnosis.
- Confidence is bounded by how much baseline evidence exists. A thin baseline
  can never produce a confident finding.
- A flat sensor never trips a finding on itself (`MAD == 0 → z = 0`).
- The DB is opened **read-only**. A running FixCore is not disturbed.

## Why this matters — the RiskGo line

End goal: a per-device risk score that surfaces malware classical AV misses.
Cryptominers, ransomware in its encryption phase, dormant RATs that still move
the needle on load, throughput, memory, or power. The behavioural finding
engine is the first stage: it reduces 24 h of raw telemetry to a few trustworthy
`BehavioralFinding` objects. The device-level score is aggregation on top,
added once the findings are stable.

## Project layout (mirrors FixCore conventions)

```
src/
  FixCore.Behavioral/                 Pure logic, net8.0, zero runtime deps.
    BehavioralContracts.cs            IBehavioralTelemetryReader,
                                       IBehavioralFindingEngine
    BehavioralModels.cs               BehavioralFinding, Severity, Options,
                                       mirrored SensorCategory/
                                       SensorMetadata/TimeSeriesPoint
                                       (dropped at integration)
    RobustBaseline.cs                 Median + MAD + robust Z
    BehavioralFindingEngine.cs        Analyze(sensor, series) → findings

  FixCore.Behavioral.Infrastructure/  Microsoft.Data.Sqlite, read-only.
    SqliteBehavioralTelemetryReader.cs

  FixCore.Behavioral.Demo/            CLI harness.
    Program.cs                        --db / --synthetic / --hours / --out
                                       / --all-categories
    SyntheticTelemetry.cs             Scenarios for machines without a FixCore DB

tests/
  FixCore.Behavioral.Tests/           xUnit 2.5.3, 11 tests, all green.
```

## Try it

Requires .NET 8 SDK.

```powershell
dotnet restore
dotnet build -c Release
dotnet test  -c Release

# Against a real FixCore installation (default: malware-relevant categories only):
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --hours 24 --out findings.json

# Same but scan every sensor:
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --all-categories

# Without a FixCore DB present:
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --synthetic
```

## Integration path (zero rewrite)

| This repo                                 | Target in FixCore-Development              |
|-------------------------------------------|--------------------------------------------|
| `src/FixCore.Behavioral/BehavioralFindingEngine.cs`  | `src/FixCore.Core/` as-is  |
| `src/FixCore.Behavioral/BehavioralContracts.cs`      | `src/FixCore.Core/` as-is  |
| `src/FixCore.Behavioral/BehavioralModels.cs`         | `src/FixCore.Core/`, drop the mirrored `TimeSeriesPoint`, `SensorMetadata`, `SensorCategory` (Core already has them) |
| `src/FixCore.Behavioral/RobustBaseline.cs`           | `src/FixCore.Core/` as-is  |
| `src/FixCore.Behavioral.Infrastructure/*`            | fold into `SqliteFixCoreRepository` (reuse the existing `GetTimeSeriesAsync`) |
| `tests/FixCore.Behavioral.Tests/*.cs`                | `tests/FixCore.Tests/Behavioral/` |

No new tables, no new providers, no new config knobs. The `Demo` project is
spike-only and does not migrate.

## Not a diagnosis

Every finding carries the sentence:
> "This is a behavioural observation, not a definitive hardware diagnosis."

That is deliberate and matches how `StorageFindingEngine` phrases its own
findings today.
