# RiskGo — der stille Wächter

> **Status: v1.0.0 — Ready to Launch (29.12.2026)**
> Die Langzeit-Spec `BehavioralLongRunSpec` ist grün, die Engine trägt
> `IsReadyForProduction = true`. Der Spike wird ab jetzt in FixCore selbst
> eingebaut. Siehe [CHANGELOG.md](CHANGELOG.md) und den
> [v1.0.0-Release](https://github.com/Qu4ntmSh4dow/fixcore-spike-finding-engine/releases/tag/v1.0.0).

## Benchmark (aus der Langzeit-Spec)

| Szenario | Erwartung | Ist |
| --- | --- | --- |
| Quiet-Baseline, 50 Läufe | FP < 2 % | **0 %** |
| Backup-Burst, 20 Läufe | 0 Eskalationen über Warning | **0** |
| GPU-Sustained-Miner, 10 Läufe | TP ≥ 95 % | **100 %** |
| Rhythmisches Beaconing, 10 Läufe | TP ≥ 95 % (Critical) | **100 %** |
| Langsamer NIC-Exfil, 10 Läufe | TP ≥ 95 % | **100 %** |

Reproduzieren: `dotnet test -c Release --filter FullyQualifiedName~BehavioralLongRunSpec`.


Das hier ist der erste Baustein für RiskGo. RiskGo ist die Idee, FixCore
beizubringen, Schadsoftware zu erkennen, die ein normales Antivirenprogramm
nicht findet. Zum Beispiel heimliche Krypto-Miner, Ransomware während sie
Dateien verschlüsselt, oder Programme die unbemerkt Daten verschicken.

## Die Grundidee in einem Satz

FixCore misst ohnehin die ganze Zeit, wie dein Rechner läuft (CPU-Last,
Temperatur, Festplatten-Tempo, Netzwerk, Speicher). Dieser Baustein merkt
sich, was bei dir normal ist, und schlägt Alarm wenn plötzlich etwas
deutlich aus dem Rahmen fällt.

## Warum das wichtig ist

Ein klassischer Virenscanner schaut nach bekannten Schädlingen — er kennt
die Steckbriefe. Neue oder gut getarnte Schädlinge haben keinen Steckbrief.
Aber fast alle hinterlassen Spuren im Verhalten des Rechners:

- Ein Krypto-Miner heizt die Grafikkarte dauerhaft auf, auch wenn du nur
  Mails liest.
- Ransomware schreibt wie verrückt auf die Festplatte, wenn sie Dateien
  verschlüsselt.
- Ein verstecktes Spionageprogramm meldet sich alle paar Minuten bei seinem
  Server. Immer im gleichen Rhythmus.

Genau solche Muster erkennt dieser Baustein, ganz ohne zu wissen was für
ein Programm dahintersteckt.

## Wie der Alarm hochgeht

Die Anzeige funktioniert wie eine Ampel mit fünf Stufen. Je mehr
Verdachtsmomente zusammenkommen, desto höher springt sie.

| Stufe             | Wann                                                             | Anzeige                |
|-------------------|------------------------------------------------------------------|------------------------|
| Lernen            | Noch nicht genug Daten um "normal" für deinen Rechner zu kennen  | grau, nichts blinkt    |
| Alles gut         | Werte liegen im üblichen Rahmen                                  | nichts                 |
| Info              | Kurz was auffällig, wahrscheinlich nichts                        | leise Notiz            |
| Hinweis           | Auffällig, aber nicht dramatisch                                 | kleiner Punkt          |
| **Warnung**       | Deutlich auffällig                                               | **gelb**               |
| **Alarm**         | Deutlich auffällig und hält länger an                            | **rot, dauerhaft**     |
| **Kritisch**      | Deutlich auffällig, hält lange an, und zeigt einen Rhythmus      | **rot, blinkend**      |

**Für kritisch-rot-blinkend müssen drei Dinge gleichzeitig zutreffen:**

1. Der Wert ist stark aus dem Rahmen gefallen.
2. Das geht seit mindestens der halben Beobachtungszeit so.
3. Es gibt einen Rhythmus dahinter — zum Beispiel alle fünf Minuten wieder
   ein Ausschlag.

Erst wenn alle drei zutreffen wird das Symbol flashing rot. Ein einzelner
kurzer Ausschlag reicht nicht. Das ist Absicht: Fehlalarme sollen selten
sein.

## Die Lernphase

Jeder Rechner tickt anders. Was bei einem Gamer-PC normale GPU-Last ist,
wäre bei einem Office-Laptop Alarm. Deshalb lernt der Baustein erst, was
bei **deinem** Rechner üblich ist. Solange nicht genug Daten da sind,
bleibt die Anzeige grau (Lernen).

## Wo das Ganze hingehört

Dieses Projekt ist ein **Vorschlag** für FixCore. Noch nicht Teil des
Hauptprojekts. Die Idee: Marco anschauen lassen, Feedback einholen, dann
in `FixCore-Development` einbauen.

Der Code redet schon jetzt in den Begriffen, die FixCore intern benutzt
(gleiche Namen für Sensoren, Messwerte und Warnstufen). Beim Einbauen muss
nichts umbenannt werden.

## Ausprobieren

Braucht .NET 8 SDK.

```powershell
dotnet restore
dotnet build -c Release
dotnet test  -c Release

# Mit Beispieldaten (ohne FixCore-Installation):
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --synthetic

# Gegen eine echte FixCore-Datenbank:
dotnet run --project src\FixCore.Behavioral.Demo -c Release -- --hours 24 --out findings.json
```

Die Beispieldaten zeigen alle vier Alarmstufen auf einen Blick: ein ruhiger
Rechner (nichts), ein kurzer CPU-Ausschlag (gelb), ein länger anhaltender
Festplatten-Ausschlag (rot), und ein rhythmischer GPU-Ausschlag der nach
Krypto-Miner aussieht (rot blinkend).

---

## Für Entwickler

Projektstruktur, lehnt sich an FixCore an:

```
src/
  FixCore.Behavioral/                 Reine Logik. net8.0, keine Laufzeit-Deps.
  FixCore.Behavioral.Infrastructure/  Lesender SQLite-Zugriff auf fixcore.db.
  FixCore.Behavioral.Demo/            CLI zum Ausprobieren.
tests/
  FixCore.Behavioral.Tests/           xUnit, 17 Tests, alle grün.
```

Der Algorithmus kombiniert drei Signale:

- **Stärke der Abweichung** — robuster Z-Score gegen Median und MAD der
  Baseline. Robust, damit ein einzelner Ausreißer nicht die Baseline kippt.
- **Dauer** — Anteil der Messpunkte im Detection-Fenster, die oberhalb der
  Notice-Schwelle liegen.
- **Rhythmus** — Autokorrelations-Peak im Detection-Fenster. Fängt
  periodische Muster von Beacons, Minern, Schreib-Bursts.

Die Severity ist `IncidentSeverity` aus `FixCore.Core.IncidentEngine`
(Info, Notice, Warning, High, Critical). `BehavioralFinding` folgt dem
Shape von `StorageFinding` plus `SensorId` und `Confidence`. Confidence ist
durch die Baseline-Reife gedeckelt — eine dünne Baseline kann nie zu einer
hohen Confidence führen (`docs/ai-diagnosis-design.md`).

Integrations-Pfad: Die Dateien in `src/FixCore.Behavioral/` wandern 1:1
nach `src/FixCore.Core/`. Die vier Kopien in `BehavioralModels.cs`
(`TimeSeriesPoint`, `SensorMetadata`, `SensorCategory`, `IncidentSeverity`)
werden gelöscht, weil Core sie bereits hat. Keine neuen Tabellen, keine
neuen Provider, keine neuen Config-Keys.

## Nicht als Diagnose gemeint

Jeder Fund trägt den Satz:
> "Das ist eine Verhaltensbeobachtung, keine Hardware-Diagnose."

Das ist bewusst gewählt und entspricht der Linie, die `StorageFindingEngine`
heute schon fährt.
