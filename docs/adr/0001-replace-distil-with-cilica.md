# ADR 0001: DistIL durch Cilica ersetzen

- **Status:** Vorgeschlagen
- **Datum:** 2026-12-11

## Kontext

Der neueste Compiler liegt im Branch `feature/new-backend-sdk` unter `NewSource/`. Dort ist [DistIL](https://github.com/dubiousconst282/DistIL) als NuGet-Paket `DistIL.Core 0.13.0-preview` direkt eingebunden in:

- `NewSource/Socordia.Build.Tasks/Socordia.Sdk.csproj`
- `NewSource/Socordia.CodeAnalysis/Socordia.CodeAnalysis.csproj`
- `NewSource/SocordiaC/SocordiaC.csproj`

Die Compiler-Pipeline (`SocordiaC/Compilation`, `SocordiaC/Stages`, `SocordiaC/Driver.cs`) verwendet DistIL-Typen. Die Anzahl der betroffenen Stellen ist noch nicht vollständig erfasst.

Laut dem README von [Cilica](https://github.com/hez2010/Cilica) ist Cilica die Fortsetzung von DistIL. Cilica hat folgende Eigenschaften:

- Lizenz: MIT
- Benötigt **.NET 10+**. Die Projekte im neuen Branch zielen auf net9.0 (`NewSource/Directory.Build.props`), daher ist das Upgrade eine Voraussetzung.
- Verteilung als NuGet-Pakete `Cilica.OptimizerTask` (MSBuild-Task, Prerelease) und `Cilica.Core` (API)
- Laut README ein **experimentelles** Projekt

## Entscheidung

1. DistIL.Core wird durch Cilica ersetzt. Zuerst wird die API-Kompatibilität geprüft, weil ein reiner Paketwechsel vermutlich nicht genügt.
2. Das Zielframework der `NewSource`-Projekte wird vorher auf net10.0 oder net11.0 gehoben (Phase 2 der Roadmap).
3. Die Einbindung erfolgt zunächst über `Cilica.Core`, da der Compiler Analysen im Code braucht und nicht nur einen Post-Build-Task. Der MSBuild-Task `Cilica.OptimizerTask` wird geprüft, falls er für den Build-Schritt genügt.
4. Die Umstellung erfolgt auf einem eigenen Branch, nicht direkt auf `feature/new-backend-sdk`.

## Konsequenzen

- **Positiv:** Gepflegter Nachfolger unter MIT-Lizenz, mit Optimierungen wie Linq-Expansion, Devirtualisierung und Inlining.
- **Negativ:** Cilica ist experimentell und die Pakete sind Prerelease. Die API kann sich ändern.
- **Risiko:** Der Compiler nutzt DistIL-Typen tief in der Pipeline. Eine inkompatible API bricht den Build an mehreren Stellen.
- **Abhängigkeit:** Die Umstellung hängt vom Framework-Upgrade ab (ADR-Punkt 2).

## Verworfene Alternativen

- **DistIL.Core 0.13.0-preview beibehalten:** Die Fortsetzung Cilica wird nicht genutzt. Das Risiko veralteter Abhängigkeiten bleibt.
- **Ohne Optimizer-Bibliothek bauen:** Die Leistungsgewinne entfallen. Ob DistIL überhaupt für Optimierung oder für Analysen genutzt wird, ist noch zu klären.
