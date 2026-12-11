---
name: cilica-optimizer
description: Replace DistIL.Core with Cilica in the Socordia compiler (NewSource). Use when asked to swap DistIL for Cilica, add Cilica.Core or Cilica.OptimizerTask, or migrate code that uses DistIL types.
---

# DistIL → Cilica (Socordia)

## Kontext
Im Branch `feature/new-backend-sdk` ist `DistIL.Core 0.13.0-preview` eingebunden in:
- `NewSource/Socordia.Build.Tasks/Socordia.Sdk.csproj`
- `NewSource/Socordia.CodeAnalysis/Socordia.CodeAnalysis.csproj`
- `NewSource/SocordiaC/SocordiaC.csproj`

Cilica ist laut README die Fortsetzung von DistIL. Cilica benötigt **.NET 10+** und ist derzeit experimentell (Prerelease). Siehe [ADR 0001](../../../docs/adr/0001-replace-distil-with-cilica.md).

## Voraussetzung
- Das Zielframework ist auf net10.0 oder höher. Erst die Skill `dotnet-net11-upgrade` ausführen.

## Schritte
1. Alle DistIL-Verwendungen erfassen: `grep -rn "DistIL" NewSource --include=*.cs --include=*.csproj`.
2. Cilica-Paket hinzufügen. Für Analysen/API: `Cilica.Core`. Für Post-Build-Optimierung: `Cilica.OptimizerTask --prerelease`.
3. DistIL-Referenzen aus den drei csproj-Dateien entfernen.
4. Bauen und die Fehlerliste nach Typ und Namespace gruppieren. Typen und Methoden einzeln auf das Cilica-Äquivalent abbilden.
5. Die Optimierung nur auf annotierte Methoden begrenzen (`[Cilica.Attributes.Optimize]`). `CilicaAllMethods` nicht setzen, solange der Nutzen nicht belegt ist.
6. Tests laufen lassen: `dotnet test NewSource/TestProject1`. Laufzeitverhalten vor und nach der Umstellung vergleichen.

## Regeln
- Auf einem eigenen Branch arbeiten, nicht direkt auf `feature/new-backend-sdk`.
- Wenn Cilica eine Funktion nicht bietet, die DistIL liefert, das im PR dokumentieren und nicht stillschweigend weglassen.
- Keine Versionen ohne Prüfung auf NuGet festlegen.
