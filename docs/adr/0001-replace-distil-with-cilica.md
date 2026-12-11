# ADR 0001: DistIL durch Cilica ersetzen und auf .NET 11 umstellen

- **Status:** Angenommen (umgesetzt auf `feature/cilica-replace-distil`, nicht gepusht)
- **Datum:** 2026-12-11

## Kontext

Der neueste Compiler liegt im Branch `feature/new-backend-sdk` unter `NewSource/`. Dort ist [DistIL](https://github.com/dubiousconst282/DistIL) als NuGet-Paket `DistIL.Core 0.13.0-preview` eingebunden in:

- `NewSource/Socordia.Build.Tasks/Socordia.Sdk.csproj`
- `NewSource/Socordia.CodeAnalysis/Socordia.CodeAnalysis.csproj`
- `NewSource/SocordiaC/SocordiaC.csproj`

Zusätzlich zieht `LanguageSdk.Templates.Core` (1.9.0 und 2.0.0) `DistIL.Core` transitiv ein. Dadurch lagen DistIL- und Cilica-Typen gleichzeitig im Projekt. Die Compiler-Pipeline nutzte DistIL-Typen in über 30 Dateien.

[Cilica](https://github.com/hez2010/Cilica) ist laut README die Fortsetzung von DistIL. Geprüft wurde:

- Die Typen entsprechen DistIL bis auf den Namespace (`DistIL.*` → `Cilica.*`). `ModuleResolver`, `ModuleDef`, `Compilation`, `PassManager` und alle Optimierungs-Passes existieren mit gleichen Signaturen.
- Cilica benötigt **.NET 10+**.
- Cilica ist laut README **experimentell**. Die Pakete sind Prerelease (`0.20.x-preview`).

## Entscheidung

1. **DistIL wird vollständig durch Cilica ersetzt.** Der Namespace wird umbenannt, die API bleibt unverändert. Eine Umbenennung genügt, ein Neuschreiben ist nicht nötig.
2. **Zielframework ist `net11.0`.** Cilica braucht net10+, und die C#-Unions im .NET-11-SDK sind die Referenz für die DU-Form.
3. **`LanguageSdk.Templates.Core` wird in den Repo vendored** (`NewSource/LanguageSdk.Templates.Core`). Im Fork wird `DistIL.Core` durch `Cilica.Core` ersetzt. Die Projektreferenz ist relativ, damit der Build auf jedem Rechner funktioniert.
4. **Socordia-Unions werden in der .NET-11-Union-Form ausgegeben.** Die DU ist ein `sealed` Struct mit `System.Runtime.CompilerServices.UnionAttribute`. Jeder Fall ist ein verschachteltes Struct mit seinen Feldern und einem Konstruktor. Die Socordia-Syntax (`type X = | Name(feld: typ) | ...`) bleibt erhalten. Die C#-`case`-Syntax wird nicht übernommen.
5. **Konstruktoren von Struct-Typen erhalten `this` als Byref.** Klassen behalten die Referenz.
6. **Die Cilica-Pakete sind fest gepinnt** (`0.20.8-preview`), weil Cilica experimentell ist.

## Konsequenzen

- **Positiv:** Gepflegter Nachfolger unter MIT-Lizenz. Der Compiler erzeugt ladbaren, ausführbaren Code (Kompatibilitätstests grün).
- **Positiv:** Keine DistIL-Abhängigkeit mehr im Compiler-Graphen.
- **Negativ:** Cilica ist experimentell. API-Änderungen sind möglich, deshalb die feste Version.
- **Negativ:** Der Templates-Fork ist jetzt im Repo vendored. Upstream-Updates müssen manuell übernommen werden.
- **Einschränkung:** Die .NET-11-Union-*Form* stimmt überein (Metadaten, Attribut, Struct-Layout). Gleichheit (`Equals`/`GetHashCode`) und Mustervergleich fehlen für Socordia-Unions noch.
- **Einschränkung:** Die C#-Discriminated-Union-Syntax (`case`) ist im .NET-11-SDK noch nicht verfügbar. Ein Vergleich mit C#-DUs auf Syntaxebene ist deshalb nicht möglich.

## Verifikation

- `NewSource/Socordia.sln` baut ohne Fehler auf net11.0.
- `NewSource/CompilerCompatibility.Tests`: 4 von 4 grün. Geprüft werden: `hello.scs` lädt und `main` läuft, sowie die DU-Form (Struct, `UnionAttribute`, Feld pro Fall).
- Nicht geprüft: der übrige Compiler (`out`-Parameter, globale Variablen, Klassen) gegen Cilica.

## Verworfene Alternativen

- **DistIL.Core 0.13.0-preview beibehalten:** Die Fortsetzung Cilica wird nicht genutzt, und der Templates-Fork zieht DistIL ohnehin mit.
- **Templates-Fork als NuGet-Paket veröffentlichen:** Erfordert eigenen Release-Prozess. Vorerst zurückgestellt zugunsten des Vendorings.
- **DU als abstrakte Basisklasse beibehalten:** Entspricht nicht der .NET-11-Union-Form.