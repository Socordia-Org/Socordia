---
name: dotnet-net11-upgrade
description: Upgrade Socordia .NET projects (NewSource and legacy Source) from net9.0/net7.0 to net11.0. Use when asked to move to .NET 11, update target frameworks, or fix build breaks after a TFM change.
---

# .NET 11 Upgrade (Socordia)

## Ziel
Alle Projekte auf `net11.0` bringen und der Build bleibt grün.

## Wo das Zielframework steht
- `NewSource/Directory.Build.props` setzt `<TargetFramework>net11.0</TargetFramework>` zentral für alle Projekte im neuen Branch (bereits umgestellt). Hier ändern, nicht in jedem Projekt.
- `NewSource/TestProject1/TestProject1.csproj` ist kaputt (Referenz auf `Backlang-Compiler`) und blockiert Tests.
- Legacy (`main`): `Source/*/*.csproj`, `VSCode-Extension/LSP/LSP-Server.csproj`, `socordia-templates/socordia-templates.csproj`, `learn-solution/Solution/Solution.scsproj`.
- Hartkodierte Stellen: `Source/Backlang.Driver/Compiling/Targets/Dotnet/DotNetAssembly.cs` (`SetTargetFramework("net7.0")`), `launch.json`, `launchSettings.json`, `runtimeconfig.json`, `VSCode-Extension/Source/client/src/assets.ts`.

## Schritte
1. Zielframework auf `net11.0` setzen (zentral in `Directory.Build.props`, wo vorhanden).
2. Hartkodierte Vorkommen mit `grep` suchen (`net7.0|net9.0`) und anpassen.
3. Pakete prüfen: `dotnet list package --outdated` und `dotnet list package --vulnerable`.
4. Bauen: `dotnet build NewSource/Socordia.sln`. Für `main` zusätzlich `Source/Backlang-Compiler.sln`.
5. Tests: `dotnet test NewSource/TestProject1`.
6. Bei Fehlern nach Ursache sortieren: Framework-Typen entfernt, Analyzer-Warnungen als Fehler, Pakete ohne net11-Unterstützung.

## Regeln
- Keine unrelated Änderungen mitschleppen.
- Legacy-Pakete mit Version `4.3.x` oder `7.0.0-preview` nur entfernen, wenn der Build ohne sie läuft.
- Cilica (Phase 3) braucht .NET 10+. Der Upgrade ist deshalb Voraussetzung dafür.
