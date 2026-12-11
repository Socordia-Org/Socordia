---
name: feature-fixtures
description: Add a compiler fixture for every language feature. Use whenever a language feature, keyword, statement, expression or declaration is added or changed in NewSource, or when the fixture coverage test fails.
---

# Feature fixtures (Socordia)

## Regel
Jedes Sprachfeature bekommt **eine eigene Fixture** unter
`NewSource/CompilerCompatibility.Tests/Fixtures/Features/<feature>.scs`.
Neue Features ohne Fixture sind nicht fertig.

## Ablauf bei einem neuen Feature
1. Fixture `Fixtures/Features/<feature>.scs` anlegen (eine Datei, minimales Beispiel).
2. Eintrag in `ParsePointFixtures` in `FeatureFixtureTests.cs` ergänzen. Der Test
   `Every_ActiveParsePoint_HasAFeatureFixture` schlägt sonst fehl.
3. Compiler neu bauen (`dotnet build NewSource/SocordiaC`), dann die Fixture kompilieren.
4. Läuft das Feature: `Feature_Compiles` deckt es ab. Wenn nötig, Laufzeitverhalten
   in `FeatureTests.cs` prüfen.
5. Funktioniert es noch nicht: Eintrag in `KnownBroken` mit Grund ergänzen und in
   `docs/ROADMAP.md` unter „Bekannte Fehler“ führen.

## Wichtig
- Nach jeder Quelltextänderung den Compiler **neu bauen**. Veraltete Binärdateien haben
  schon mehrfach falsche Testergebnisse erzeugt.
- Bekannte Fehler werden **nicht** übersprungen, sondern als „muss fehlschlagen“ geprüft.
  Wird ein Feature repariert, schlägt sein Test an, und der Eintrag muss entfernt werden.
- Syntax aus bestehenden Beispielen übernehmen (z. B. `using C as Color;` aus
  `SocordiaC/compilation.scs`), nicht raten.