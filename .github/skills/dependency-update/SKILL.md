---
name: dependency-update
description: Update NuGet package references in Socordia projects safely. Use when asked to update dependencies, remove outdated or legacy packages, pin wildcard versions, or check for vulnerabilities.
---

# Dependency-Update (Socordia)

## Ziel
Alle NuGet-Pakete auf aktuelle, stabile Versionen bringen, ohne den Build zu brechen.

## Schritte
1. Ist-Stand erfassen: `dotnet list package --outdated` und `dotnet list package --vulnerable --include-transitive`.
2. Gruppen bilden:
   - **Framework-nahe Pakete** (`System.Composition`, `System.ComponentModel.Composition`, `Microsoft.Build.*`): auf die Version des Zielframeworks heben.
   - **Legacy-Pakete** (`System.Runtime 4.3.1`, `System.Resources.ResourceManager 4.3.0`, `System.IO.FileSystem.Primitives 4.3.0`, `System.Runtime.Experimental 7.0.0-preview`): prüfen, ob sie entfernbar sind. Entfernen und bauen.
   - **Compiler-Abhängigkeiten** (`Loyc.Syntax`, `LeMP`, `Flo`, `Furesoft.Core.CodeDom.*`, `CommandLineParser`, `Newtonsoft.Json`): nur mit Changelog-Prüfung aktualisieren.
   - **Tests** (`MSTest.*`, `Microsoft.NET.Test.Sdk`, `coverlet.collector`): gemeinsam aktualisieren.
3. Unbestimmte Versionen fixieren: `Microsoft.TemplateEngine.Tasks Version="*"` in `socordia-templates` durch eine feste Version ersetzen.
4. Pro Gruppe ändern, dann `dotnet build` und `dotnet test`. Nicht alles auf einmal.
5. Dependabot: `.github/dependabot.yml` für Socordia und socordia-templates ergänzen (in `learn` und `VSCode-Extension` existiert es bereits als Vorlage).

## Regeln
- Keine Major-Sprünge ohne Prüfung des Changelogs.
- Versionen nur in den Projektdateien ändern, nicht in `obj/`.
- `obj/`, `bin/` und `project.assets.json` sind generiert und werden nicht committet.
