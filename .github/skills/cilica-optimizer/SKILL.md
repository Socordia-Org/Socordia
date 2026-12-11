---
name: cilica-optimizer
description: Work with the Cilica IL library in the Socordia compiler (NewSource). Use when adding or updating Cilica.Core, when code needs the Cilica namespaces, or when a DistIL reference reappears.
---

# Cilica (Socordia)

## Stand
DistIL ist vollständig durch **Cilica.Core 0.20.8-preview** ersetzt (siehe [ADR 0001](../../../docs/adr/0001-replace-distil-with-cilica.md)). Die API entspricht DistIL bis auf den Namespace (`DistIL.*` → `Cilica.*`).

- Paket fest gepinnt in `SocordiaC.csproj`, `Socordia.CodeAnalysis.csproj`, `Socordia.Sdk.csproj`.
- `LanguageSdk.Templates.Core` liegt vendored unter `NewSource/LanguageSdk.Templates.Core` und nutzt bereits Cilica.
- Zielframework: net11.0.

## Regeln
- Keine `DistIL`-Verweise mehr im Code. Prüfen mit `git grep -n DistIL -- NewSource`.
- Namespaces: `Cilica`, `Cilica.AsmIO`, `Cilica.IR`, `Cilica.Passes`.
- Optimierungsstufen werden in `Optimizer.DefineDefaults()` definiert, bevor `CreatePassManager` aufgerufen wird. Sonst fehlt die Stufe (`KeyNotFoundException`).
- Cilica ist experimentell: Version nur bewusst anheben und Kompatibilitätstests laufen lassen.

## Prüfen
1. `dotnet build NewSource/Socordia.sln`
2. `dotnet test NewSource/CompilerCompatibility.Tests`

## Offen
- Optimierte Ausgabe gegen Laufzeitverhalten prüfen (Release-Build).
- Optimierung auf annotierte Methoden begrenzen (derzeit gesamte Ausgabe).