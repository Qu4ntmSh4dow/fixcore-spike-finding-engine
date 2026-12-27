# FixCore.Behavioral — Spike

A read-only behavioural-anomaly engine on top of the telemetry FixCore already
collects. This is a **proposal spike** to be shown and discussed, not a merged
feature — see "Integration path" below for how it drops into
`marcograbitzky/FixCore-Development` without rework.

## What it does

Reads the `Sensors` and `SensorSamples` tables of FixCore's own
`%LocalAppData%\FixCore\data\fixcore.db` (no new collection, no new providers)
and emits `BehavioralFinding` objects for sensors that are far from their own
recent baseline.

The engine follows the rules in FixCore's `AGENTS.md` and
`docs/ai-diagnosis-design.md`:

- It **does not invent causes or defects.** Findings describe the observation
  ("this sensor sits far from its own recent baseline"), not a diagnosis.
- Confidence is bounded by how much baseline evidence exists. A thin baseline
  can never produce a confident finding.
- A flat sensor never trips a finding on itself (`MAD == 0 → z = 0`).
- The DB is opened **read-only**. Running FixCore is not disturbed.

## Project layout (mirrors FixCore conventions)

```
src/
  FixCore.Behavioral/                 Pure logic, net8.0, zero runtime deps.
    BehavioralContracts.cs            IBehavioralTelemetryReader,
                                       IBehavioralFindingEngine
    BehavioralModels.cs               BehavioralFinding, Severity, Options
    RobustBaseline.cs                 Median + MAD + robust Z
    BehavioralFindingEngine.cs        Analyze(sensor, samples) → findings

  FixCore.Behavioral.Infrastructure/  Microsoft.Data.Sqlite, read-only.
    SqliteBehavioralTelemetryReader.cs

  FixCore.Behavioral.Demo/            CLI harness.
    Program.cs                        --db / --synthetic / --hours / --out
    SyntheticTelemetry.cs             Scenarios for machines without a FixCore DB

tests/
  FixCore.Behavioral.Tests/           xUnit 2.5.3, Microsoft.NET.Test.Sdk 17.8.0
```

## Try it on your own machine

Requires .NET 8 SDK.

```powershell
dotnet restore
dotnet build -c Release
dotnet test  -c Release
# run against an existing FixCore installation:
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --hours 24 --out findings.json
# run against generated telemetry when no FixCore DB is present:
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --synthetic
```

## Integration path (zero rewrite)

When accepted, the two code projects drop into FixCore-Development unchanged:

| This repo                                 | Target in FixCore-Development              |
|-------------------------------------------|--------------------------------------------|
| `src/FixCore.Behavioral/*.cs`             | `src/FixCore.Core/` as `Behavioral*.cs`    |
| `src/FixCore.Behavioral.Infrastructure/*` | folded into `SqliteFixCoreRepository` (reuse the existing `GetTimeSeriesAsync`) |
| `tests/FixCore.Behavioral.Tests/*.cs`     | `tests/FixCore.Tests/Behavioral/`          |

No new tables, no new providers, no new config knobs. The `Demo` project is
spike-only and does not migrate.

## Why robust Z-score, not an ML model

`docs/ai-diagnosis-design.md` requires any future AI explanation to stay inside
the evidence model and never invent causes. A median + MAD detector satisfies
that constraint by construction: every finding is reproducible from the
numbers in the Evidence field. An ML model (Isolation Forest / HST) can later
be added as an **additional** finding source under admin control, as a second
opinion. It is not needed to ship a useful first version.

## Not a diagnosis

Every finding carries the sentence:
> "This is a behavioural observation, not a definitive hardware diagnosis."

That is deliberate and matches how `StorageFindingEngine` phrases its own
findings today.
