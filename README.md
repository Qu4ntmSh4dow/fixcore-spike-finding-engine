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

Uses FixCore.Core names end-to-end. No new vocabulary where Core already
has one:

| FixCore.Core name        | Where the spike uses it |
|--------------------------|-------------------------|
| `TimeSeriesPoint`        | input to the engine, output of the reader |
| `SensorMetadata`         | sensor identity carried through the engine |
| `SensorCategory`         | pre-filter to malware-relevant categories |
| `IncidentSeverity`       | **severity on every finding** — 5 stepwise levels, same enum IncidentEngine already uses |
| shape of `StorageFinding`| mirrored by `BehavioralFinding` |

## Stepwise escalation (yellow → red)

Every finding carries one of the existing `IncidentSeverity` levels. The
engine combines three independent dimensions and all three must line up
before it hits the red band:

1. **Baseline maturity** — needs ≥ 600 samples (≈ 10 min at 1 Hz) before
   the engine even looks for an anomaly. While that bar is not cleared the
   engine stays silent; the UI reads this as "Learning".
2. **Magnitude** — peak robust Z in the detection window.
3. **Duration** — fraction of the detection window above the Notice-Z line.
4. **Rhythm** — autocorrelation peak of the detection window (catches
   periodic beacons, miner cadences, scripted write-bursts).

Escalation table:

| Peak Z   | Duration | Rhythm   | Severity                   | UI meaning          |
|----------|----------|----------|----------------------------|---------------------|
| < Notice | any      | any      | *no finding*               | grey / nothing      |
| ≥ Notice | short    | low      | `Info`                     | FYI, no indicator   |
| ≥ Notice | ≥ 30 %   | low      | `Notice`                   | subtle note         |
| ≥ Warning OR ≥ 30 % duration | —  | —   | `Warning`                  | **yellow**          |
| ≥ Warning AND ≥ 50 % duration | — | —   | `High`                     | **red, steady**     |
| ≥ Critical AND ≥ 50 % AND rhythm present | — | — | `Critical`      | **red, flashing**   |

Confidence is bounded by baseline maturity, so a thin baseline can never
push a finding into the red band (`docs/ai-diagnosis-design.md`).

## Demo output

The spike's synthetic harness lines the four bands up directly:

```
Severity=Warning    Confidence=0.73  CPU package load (short spike)
Severity=Critical   Confidence=1.00  Disk C: write throughput (sustained burst)
Severity=Critical   Confidence=1.00  GPU load (sustained + rhythmic, looks like a miner beacon)
```

Quiet GPU temperature emits nothing, as expected.

## Why this matters — the RiskGo line

End goal: a per-device risk score that surfaces malware classical AV misses.
Cryptominers, ransomware in its encryption phase, dormant RATs that still move
the needle on load, throughput, memory, or power. The behavioural finding
engine is the first stage: it reduces 24 h of raw telemetry to a few trustworthy
`BehavioralFinding` objects. The per-device score is aggregation on top,
added once the findings are stable.

## Project layout (mirrors FixCore conventions)

```
src/
  FixCore.Behavioral/                 Pure logic, net8.0, zero runtime deps.
    BehavioralContracts.cs            IBehavioralTelemetryReader,
                                       IBehavioralFindingEngine
    BehavioralModels.cs               BehavioralFinding, Options, filter,
                                       mirrored SensorCategory/SensorMetadata/
                                       TimeSeriesPoint/IncidentSeverity
                                       (dropped at integration)
    RobustBaseline.cs                 Median + MAD + robust Z + autocorrelation
    BehavioralFindingEngine.cs        Analyze(sensor, series) → findings

  FixCore.Behavioral.Infrastructure/  Microsoft.Data.Sqlite, read-only.
    SqliteBehavioralTelemetryReader.cs

  FixCore.Behavioral.Demo/            CLI harness.
    Program.cs                        --db / --synthetic / --hours / --out
                                       / --all-categories
    SyntheticTelemetry.cs             Four scenarios covering all four bands

tests/
  FixCore.Behavioral.Tests/           xUnit 2.5.3, 17 tests, all green.
```

## Try it

Requires .NET 8 SDK.

```powershell
dotnet restore
dotnet build -c Release
dotnet test  -c Release

# Against a real FixCore installation (default: malware-relevant categories):
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --hours 24 --out findings.json

# Same but scan every sensor:
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --all-categories

# Without a FixCore DB present:
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --synthetic
```

## Integration path (zero rename, zero rewrite)

Every name in `FixCore.Behavioral` that already exists in `FixCore.Core` is a
1:1 copy. At integration those copies go away and Core's own types take over
without touching any signature.

| This repo                                            | Target in FixCore-Development |
|------------------------------------------------------|-------------------------------|
| `src/FixCore.Behavioral/BehavioralFindingEngine.cs`  | `src/FixCore.Core/` as-is |
| `src/FixCore.Behavioral/BehavioralContracts.cs`      | `src/FixCore.Core/` as-is |
| `src/FixCore.Behavioral/BehavioralModels.cs`         | `src/FixCore.Core/`, delete the mirrored `TimeSeriesPoint`, `SensorMetadata`, `SensorCategory`, `IncidentSeverity` (Core already has them all) |
| `src/FixCore.Behavioral/RobustBaseline.cs`           | `src/FixCore.Core/` as-is |
| `src/FixCore.Behavioral.Infrastructure/*`            | fold into `SqliteFixCoreRepository` (reuse the existing `GetTimeSeriesAsync`) |
| `tests/FixCore.Behavioral.Tests/*.cs`                | `tests/FixCore.Tests/Behavioral/` |

No new tables, no new providers, no new config knobs, no new enums. The
`Demo` project is spike-only and does not migrate.

## Not a diagnosis

Every finding carries the sentence:
> "This is a behavioural observation, not a definitive hardware diagnosis."

That is deliberate and matches how `StorageFindingEngine` phrases its own
findings today (`docs/ai-diagnosis-design.md`).
