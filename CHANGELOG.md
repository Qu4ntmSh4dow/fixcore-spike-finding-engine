# Changelog — fixcore-spike-finding-engine

Alle bedeutenden Änderungen an diesem Spike. Format: Keep a Changelog 1.1.
Versions-Nummern folgen SemVer.

## [1.0.0] — 2026-12-29 — Ready to Launch

Erste produktionsreife Fassung. Der Spike wird ab jetzt als Baustein in
FixCore selbst eingebaut.

### Added

- `BehavioralFindingEngine.IsReadyForProduction = true` als harter Freigabe-
  Marker. Konsumenten können gegen die Konstante bauen und wissen: das Teil
  ist durch den Langzeit-Test.
- `BehavioralFindingEngine.Version = "1.0.0"` als sprechender String für die
  App und das Monitoring.
- `BehavioralLongRunSpec` — Langzeit-Spec, die den Ready-to-Launch-Marker
  gated:
    - FP-Rate < 2 % auf 50 unabhängigen 48-h-Baselines.
    - FP-Rate = 0 % bei gelegentlichen nächtlichen Backup-Bursts.
    - TP-Rate ≥ 95 % für drei Miner-/Beaconing-/Exfil-Szenarien.

### Benchmark (aus `BehavioralLongRunSpec`)

| Szenario | Erwartung | Ist |
| --- | --- | --- |
| Quiet-Baseline, 50 Läufe | FP < 2 % | **0 %** |
| Backup-Burst, 20 Läufe | 0 Eskalationen über Warning | **0** |
| GPU-Sustained-Miner, 10 Läufe | TP ≥ 95 % | **100 %** |
| Rhythmisches Beaconing, 10 Läufe | TP ≥ 95 % (Critical) | **100 %** |
| Langsamer NIC-Exfil, 10 Läufe | TP ≥ 95 % | **100 %** |

### Rationale

Der Spike war seit 27.12. in Erprobung. Die stepwise-Eskalation
(Magnitude / Duration / Rhythm) hat sich beim Draufschauen auf echte
Sensor-Reihen (CPU, GPU, Disk, NIC) stabil gezeigt. Die Langzeit-Spec macht
daraus eine Regressions-Garantie — jede Änderung an der Engine muss daran
vorbei.

## [0.1.0] — 2026-12-27

Erstes lauffähiges Grundgerüst. Stepwise-Eskalation, Rhythmus-Erkennung
via Autokorrelation, Robust-Baseline (Median + MAD), erste Tests.
