# Socordia – Roadmap

Stand: 2026-12-11 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (29 offen, 19 geschlossen) und den Projektdateien der geklonten Repos.

Die übrigen Repos der Organisation (VSCode-Extension, learn, learn-solution, socordia-templates, socordia-org.github.io, Proposals) haben **keine offenen Issues**. Sie werden in den Phasen 2 und 3 nur für Upgrades berücksichtigt.

---

## Phase 0 – Vorbereitung (erledigt)

- [x] Alle 7 Repos der Organisation geklont (in diesen Ordner)
- [x] Issues des Haupt-Repos gesichtet

## Phase 1 – „Distil“ identifiziert (Basis für Phase 3)

- [x] Der neueste Compiler liegt im Branch `feature/new-backend-sdk` (nicht `new-backend`) unter `src/`. `main` ist veraltet.
- [x] „Distil“ ist **DistIL** (dubiousconst282/DistIL). Die Abhängigkeit `DistIL.Core 0.13.0-preview` ist direkt eingebunden in:
  - `src/Socordia.Build.Tasks/Socordia.Sdk.csproj`
  - `src/Socordia.CodeAnalysis/Socordia.CodeAnalysis.csproj`
  - `src/SocordiaC/SocordiaC.csproj`
- [x] Im Code werden DistIL-Typen in der Compiler-Pipeline verwendet (u. a. `SocordiaC/Compilation/*`, `SocordiaC/Stages/*`, `SocordiaC/Driver.cs`). Der genaue Umfang muss beim Ersetzen per Build-Fehlerliste ermittelt werden.
- [x] Zielframework auf **net11.0** umgestellt (Socordia und Templates-Fork).
- [x] Cilica ist API-kompatibel zu DistIL (nur Namespace-Umbenennung). Siehe ADR 0001.
- [x] Verifiziert (Branch `feature/new-backend-sdk` ausgecheckt, .NET-11-SDK vorhanden): `dotnet build src/Socordia.sln` läuft erfolgreich durch (Exit 0, nur Warnungen).
- [x] **Bekannter Fehler (behoben):** `src/TestProject1` referenziert jetzt `Socordia.CodeAnalysis` statt des Backlang-Stands in `Source/`. Das Projekt ist noch nicht in `Socordia.sln` eingebunden, die Tests sind daher noch nicht ausgeführt.
- [ ] Sicherheitswarnungen NU1903 für `Microsoft.Build.Tasks.Core` und `Microsoft.Build.Utilities.Core` 17.12.6 (High). Upgrade auf neuere Version einplanen.

**Hinweis zu `main`:** Die Phasen 2 und 4 unten beziehen sich auf den Stand von `main`. Auf `feature/new-backend-sdk` sind unter anderem Out-Parameter, Type-Aliase und globale Variablen bereits umgesetzt (Commits „Add out parameters“, „type aliases“, „global variables“). Einige offene Issues (#222, #200, #223) könnten dort erledigt sein und sollten gegen den neuen Branch geprüft werden.

**Ziel-Frameworks im neuen Branch:** `src/Directory.Build.props` setzt `net9.0` für alle Projekte. `TestProject1` setzt `net9.0` zusätzlich.

## Phase 2 – Dependency-Update und Upgrade auf .NET 11

Ziel: alle Projekte auf **net11.0** und alle NuGet-Pakete auf den aktuellen stabilen Stand. Cilica braucht .NET 10+, deshalb ist dieser Schritt Voraussetzung für Phase 3.

### 2.1 Hartkodierte Zielframeworks (Stand: net9.0 bzw. net7.0)

| Datei | Aktuell | Ziel |
|---|---|---|
| `src/*/*.csproj` (13 Projekte) | net9.0 | net11.0 |

| `VSCode-Extension/LSP/LSP-Server.csproj` | net9.0 | net11.0 |
| `socordia-templates/socordia-templates.csproj` | net9.0 | net11.0 |
| `learn-solution/Solution/Solution.scsproj` | net9.0 | net11.0 |

| `.vscode/launch.json`, `Backlang-Compiler/Properties/launchSettings.json` | Pfade/Args mit `net7.0` | net11.0 |

| `VSCode-Extension/Source/client/src/assets.ts:115` | `"net7.0"` | net11.0 |

### 2.2 NuGet-Pakete

Die aktuellen Versionen müssen beim Update gegen NuGet geprüft werden. Auffällig sind:

- **Veraltete Legacy-Pakete (4.3.x / preview):** `System.Runtime 4.3.1`, `System.Runtime.Experimental 7.0.0-preview.2.22152.2`, `System.Resources.ResourceManager 4.3.0`, `System.IO.FileSystem.Primitives 4.3.0`. Diese sind mit net11.0 meist überflüssig und sollten entfernt werden.
- **Unbestimmte Version:** `Microsoft.TemplateEngine.Tasks Version="*"` in `socordia-templates`. Auf feste Version pinnen.
- **Veraltet:** `OmniSharp.Extensions.LanguageServer 0.19.9`, `Microsoft.Build 17.12.6`, `Microsoft.Build.Utilities.Core 17.12.6`, `Microsoft.SourceLink.GitHub 8.0.0`, `System.Composition(.Hosting) 9.0.0`, `System.ComponentModel.Composition 9.0.0`.
- **Tests:** `Microsoft.NET.Test.Sdk 17.12.0`, `MSTest.TestAdapter/TestFramework 3.6.3`, `coverlet.collector 6.0.2`.
- **Compiler-Abhängigkeiten:** `Loyc.Syntax 30.1.3`, `LeMP 30.1.3`, `Flo 0.3.0`, `Furesoft.Core.CodeDom.* 1.0.49`, `CommandLineParser 2.9.1`, `Newtonsoft.Json 13.0.3`.
- **Eigene Backlang-Pakete:** `Backlang.Codeanalysis/Contracts/Driver 1.0.84` (VSCode-LSP), `Backlang.Templates 1.0.9` (NET.Sdk). Prüfen, ob es neuere Versionen aus dem Socordia-Repo gibt.
- **Dependabot:** In `learn` und `VSCode-Extension` ist `.github/dependabot.yml` vorhanden. Für `Socordia` und `socordia-templates` fehlt sie und sollte ergänzt werden.

### 2.3 Vorgehen

1. Zielframework der Projekte auf net11.0 setzen (`Directory.Build.props` oder `Version.props` als zentrale Stelle nutzen, falls möglich).
2. Pakete aktualisieren, Legacy-Pakete entfernen.
3. `dotnet build` für Socordia (`Source\Backlang-Compiler.sln`), VSCode-Extension (`LSP\LSP-Server.sln`) und socordia-templates.
4. `dotnet test` für `TestProject1`.
5. Tests grün, dann Phase 3.

Tipp: die Skill `dotnet-net11-upgrade` und `dependency-update` beschreiben diese Schritte im Detail (siehe `.github/skills/`).

## Phase 3 – Distil durch Cilica ersetzen (nach Phase 1 und 2)

Entscheidung siehe [ADR 0001](adr/0001-replace-distil-with-cilica.md).

- [x] Abhängigkeit identifiziert (DistIL.Core, direkt und transitiv über LanguageSdk.Templates.Core)
- [x] `Cilica.Core` 0.20.8-preview eingebunden (fest gepinnt). `Cilica.OptimizerTask` nicht genutzt.
- [ ] Optimierung auf betroffene Methoden beschränken (offen: Optimierungsstufen werden derzeit für die gesamte Ausgabe angewendet)
- [ ] Build in Release-Modus prüfen und Laufzeitverhalten der optimierten Ausgabe mit Tests validieren (offen)
- [x] Skill `cilica-optimizer` angewendet

## Phase 4 – Offene Issues (Socordia-Org/Socordia)

Sortiert nach Bereich. Die Issues mit „is implemented“ im Titel sind teilweise Tracking-Issues, die nach Prüfung geschlossen werden können.

### 4.1 Sprachfeatures (Compiler)

- [ ] #223 Add params parameter
- [ ] #222 Add out parameter to functions
- [ ] #207 Make primary ctor working
- [ ] #208 generate a copy ctor like C# records does
- [ ] #210 generate Deconstruct for classes/structs
- [ ] #182 Define multiple variables with one single line (Feature)
- [ ] #183 Is Pattern for ranges (Feature)
- [ ] #216 working string interpolation implementation
- [ ] #218 working unit of measure types
- [ ] #220 implement decimal type use (Feature)
- [ ] #219 add module initializer (Feature)
- [ ] #217 add metrices

### 4.2 Umgesetzte Sprachkonstrukte (prüfen und ggf. schließen)

- [ ] #193 If-Statement is implemented
- [ ] #194 While-statement is implemented
- [ ] #195 for loop is implemented
- [ ] #196 extension methods are implemented
- [ ] #197 unit of measure types are implemented
- [ ] #198 classes, structs, unions are implemented
- [ ] #199 free functions are implemented
- [ ] #200 global variables are implemented
- [ ] #201 discriminated union is implemented
- [x] **Socordia-DU in .NET-11-Union-Form ausgegeben** (`sealed` Struct mit `UnionAttribute`, ein verschachteltes Struct pro Fall mit Feldern). Geprüft durch `CompilerCompatibility.Tests`. Siehe ADR 0001.
  - [ ] Gleichheit (`Equals`/`GetHashCode`) für Socordia-DUs implementieren
  - [ ] Mustervergleich (`switch`) über Socordia-DUs
  - [ ] Abgleich mit C#-Union-Metadaten (Attribute, Signaturen) als Testgruppe
  - Hinweis: Die C#-`case`-Syntax ist im .NET-11-SDK noch nicht verfügbar. Socordia behält seine eigene Syntax (`type X = | Name(feld: typ)`).
- [ ] #203 Ranges are implemented
- [ ] #204 member functions are implemented
- [ ] #205 interfaces are implemented
- [ ] #206 Ctor and dtor are implemented
- [ ] #209 operator overloading is implemented

### 4.3 Infrastruktur und Tooling

- [ ] #202 vs code extension is ported to new ast (betrifft VSCode-Extension)
- [ ] #214 All nodes have their source location saved
- [ ] #215 Compiler debugging options

## Hinweise

- Die 19 geschlossenen Issues sind nicht aufgeführt. Die Liste oben enthält nur offene Punkte.
- Die Issue-Zusammenfassung stammt von den Titeln. Die Beschreibungen wurden nicht einzeln gelesen.

## Phase 5 – Compiler-Kompatibilitätstests (in Arbeit)

- [x] Testprojekt src/CompilerCompatibility.Tests (net10.0). Startet SocordiaC als Prozess und prüft die erzeugte Assembly.
- [x] Defekt behoben: Die Ausgabe war nicht ladbar. Ursachen: (1) Main war sync void und kehrte vor dem Schreiben zurück, (2) die Assembly hatte einen leeren Namen, (3) DefineDefaults() fehlte, sodass die Optimierungsstufe O0 nicht existierte.
- [x] hello.scs wird kompiliert, lädt und main läuft (beide Tests grün).
- [x] Assembly-Version: Platzhalter 1.0.65535.65535 behoben. Ursache: Version.Parse setzt Build/Revision auf -1, beim Schreiben wird das zu 65535. Jetzt auf vier Komponenten normalisiert (1.0.0.0).
- [ ] **Offen:** src/SocordiaC und Socordia.Build.Tasks referenzieren LanguageSdk.Templates.Core über einen relativen Pfad außerhalb des Repos (..\..\..\LanguageSdk.Templates). Das ist nicht portabel. Der Fork muss als Paket veröffentlicht oder per Submodule eingebunden werden.
- [ ] Metadaten-Vergleich mit einer C#-Referenz (Typen, Methoden, Signaturen) als zweite Testgruppe.
- [ ] IL-Vergleich mit einem Disassembler (z. B. ICSharpCode.Decompiler) als dritte Testgruppe.
- [x] Testgruppe DU-Form: Struct, UnionAttribute, Feld pro Fall (DiscriminatedUnionTests).
- [x] Jede Kompilation erhält einen eigenen Root-Namespace, damit mehrere Assemblies in einem Prozess laden.
- [ ] Regressionstests für out-Parameter, globale Variablen, Klassen und SdkSample/program.scs (offen, siehe Priorität 1).

## Phase 6 – Unit-of-Measure-Konvertierungsregeln (geplant)

Bezug: Issues #197 (unit of measure types are implemented) und #218 (working unit of measure types).

Ziel: Der Nutzer definiert Regeln, wie eine Unit in eine andere umgerechnet wird. Gibt es für einen Wechsel keine Regel, ist das ein echter Typfehler. Es gibt keine stille Umwandlung.

Heute: Eine Unit ist ein `Measure`-Typ um einen Zahlenwert (`CollectUnitsListener`). Konvertierungen sind teilweise umgesetzt (siehe Stand unten). Zusammengesetzte Units mit `/` und `*` sind in Arbeit: Parser und Namensbildung stehen, Tests und Codegenerierung fehlen noch (siehe [ADR 0003](./adr/0003-unit-conversion-rules.md#zusammengesetzte-units)).

Schritte:
1. Syntax für Konvertierungsregeln entwerfen. Prüfen, ob `rules for` (`RulesForDeclarationParser`) wiederverwendbar ist.
2. Modell: Konvertierungen als gerichteter Graph zwischen Units, mit Faktor oder Funktion. Die Auflösung (direkt, rückwärts, transitiv) festlegen.
3. Typprüfung: Eine Operation oder Zuweisung zwischen verschiedenen Units ohne passende Regel erzeugt einen Fehler mit Position.
4. Codegen: Bei gefundener Regel wird die Umrechnung eingefügt. Der Faktor wird als Konstante emittiert.
5. Fixtures (Pflicht laut Feature-Fixtures-Skill) mit einem Positivfall und einem Negativfall „fehlende Regel“.

Stand: `+` und `-` zwischen gleichen Units arbeiten auf dem Rohwert (`value__`) und liefern wieder die Unit (Test `SameUnitAddition_AddsRawValues`). Mismatch-Prüfung: Ein Operator zwischen verschiedenen Units ohne Regel ist ein Compilerfehler (Test `MixedUnitAddition_WithoutRule_IsCompilerError`).

Offen für die Konvertierung über Regeln (Befunde):
- Erledigt: Jede Regel erzeugt eine `CompilerGenerated`-Methode `ConvertTo<Einheit>`. Ihr Körper wird direkt aus der Regel kompiliert, ohne AST-Kopie (Test `ConversionRule_CreatesGeneratedConvertMethod`).
- Erledigt: Skalar-Multiplikation `unit * Zahl` (und umgekehrt) skaliert den Rohwert und behält die Unit (Test `UnitScalarMultiplication_ScalesRawValue`).
- Offen: Ein Regelkörper behält die Quell-Unit. Das Ergebnis muss in die Ziel-Unit umverpackt werden, sonst ist `to cm(x: m): cm { return x * 100; }` ein Typfehler. `rules-for` steht deshalb als bekannte Lücke.
- Erledigt: Ein Operator zwischen verschiedenen Units ruft die passende Regel auf, `ConvertTo<linke Unit>` mit dem rechten Operanden. `1 cm + 2 m` ergibt 201 cm (Test `MixedUnitAddition_ConvertsWithRule`). Ohne Regel bleibt der Fehler.
- Erledigt: Transitivität. Fehlt eine direkte Regel, sucht der Compiler den kürzesten Pfad über Zwischen-Units (Breitensuche über die `ConvertTo`-Methoden) und ruft die Regeln nacheinander auf. `1 cm + 1 km` ergibt 100 001 cm (Test `TransitiveConversion_ChainsRulesThroughMiddleUnit`).
- Offen: Mehrdeutige Pfade als Fehler. Heute wird bei gleich langen Pfaden der erste gewählt, was ADR 0003 (Folge 6) widerspricht.
- Erledigt: Typ-Cast `<ausdruck> as unit <einheit>` (Test `CastExpression_ConvertsToNamedUnit`). `as` bleibt ein Schlüsselwort: direkt nach `using` ist es ein Alias, in Ausdrücken ein Cast. Der Cast nutzt die Regeln wie die Umrechnung.
- Entschieden: Multiplikation zweier Units ist ein Compilerfehler (Test `MultiplyingTwoUnits_IsCompilerError`), weil das Ergebnis (z. B. eine Fläche aus `m * dm`) keine Unit ist. Der Ergebnistyp wird explizit über `as` angegeben, sobald eine Regel dafür existiert. Der Beispielausdruck `(1 m * 1 dm) as unit cm` war nur eine Illustration für den Cast und ist kein eigenes Ziel.
- Offen: Casts zwischen Units und Nicht-Units (nur Units sind heute unterstützt).
- Der Regelkörper braucht Skalar-Multiplikation auf Units (`x * 100`), die noch nicht existiert.
- Parameter: Die Parameterliste kommt über Signature korrekt im Funktionskörper an (Test TwoParameters_BothReachBody).
- Benötigt: Graph aus den Regeln, Pfadsuche (kürzester Pfad, Fehler bei Mehrdeutigkeit), Aufruf der Regelfunktion im Ausdruck.
6. Voraussetzung: der bekannte Fehler `unit cm` (NullReferenceException) muss zuerst behoben sein.

Entschieden (siehe [ADR 0003](./adr/0003-unit-conversion-rules.md)):
- Regeln sind transitiv (cm → m → km gilt automatisch).
- Regeln sind umkehrbar, sofern eine Umkehrung angegeben ist (`from`). Ohne `from` gilt die Regel nur einseitig.
- Regeln sind beliebige Funktionen, keine reinen Faktoren.
- Fehlende Regel ist ein Typfehler; mehrdeutige Pfade sind ebenfalls ein Fehler.

Noch offen:
- Regelsyntax: Entwurf mit `to`/`from` steht in ADR 0003, Implementierung und Prüfung der Schlüsselwörter offen.
- Genauigkeit: `double` oder `decimal` (#220).

## Phase 7 – Vordefinierte Einheiten in der Standardbibliothek (geplant)

Ziel: Eine Standardbibliothek mit vordefinierten Einheiten, die ohne eigene Deklaration nutzbar sind.

Heute gibt es keine Standardbibliothek. `Socordia.Runtime` enthält nur das `UnitAttribute`.

Schritte:
1. Standardbibliothek als eigenen Namespace (`std`) anlegen und mit dem Compiler ausliefern.
2. Basis-Units deklarieren: `unit <name> of f64;` (Syntax siehe ADR 0003).
3. Konvertierungsregeln für Länge (mm, cm, m, km), Masse (g, kg) und Zeit (s, min, h) als `rules for`-Blöcke mit `to`/`from` schreiben.
4. Computer-Einheiten als eigene Familie:
   - Datengröße binär: B, KiB, MiB, GiB, TiB (1 KiB = 1024 B).
   - Datengröße dezimal: B, kB, MB, GB, TB (1 kB = 1000 B). Beide Familien bleiben getrennt, damit `KiB` und `kB` nie verwechselt werden.
   - Pixel: `px` ist keine feste physikalische Länge. Die Umrechnung `px` ↔ `cm` braucht eine Pixeldichte (dpi). Sie wird als Regel mit einem Parameter modelliert, nicht als Konstante.
   - Weitere: Bit ↔ Byte (8 Bit = 1 B), Frequenz (Hz, kHz, MHz, GHz), Winkel bei Bedarf.
5. Fixture pro Einheitenfamilie und ein Test, dass eine fehlende Regel einen Typfehler erzeugt. Für die Computer-Einheiten zusätzlich: `KiB` und `kB` dürfen nicht implizit gleichgesetzt werden.
6. Abhängigkeit: Phase 6 (Typprüfung und Codegen für Regeln) muss zuerst stehen.

Entschieden: Jede Pixel-Umrechnung verlangt die dpi explizit. Es gibt keinen Standardwert (z. B. 96 dpi).

Umgesetzt: Die Module `Socordia.Base`, `Socordia.Base.Units` und `Socordia.Base.Macros` werden standardmäßig importiert. Ein Programm, das die Basisbibliothek referenziert, nutzt deren Units, Regeln und Makros ohne `import` und ohne `--reference-namespace`. Mit `--no-default-imports` lässt sich das abschalten.

## Phase 9 – async/await mit der .NET-11-Runtime-Async-API (geplant)

Ziel: `async` und `await` in Socordia, abgebildet auf die Runtime-Async-Unterstützung von .NET 11.

Belegt:
- Cilica stellt `MethodDesc.IsRuntimeAsync` bereit. Die Runtime schreibt den async-Körper und die Rückgabekonvention um, und dieses Feld zeigt es an.

Nicht belegt, vor der Umsetzung zu klären:
- Wie ein Socordia-`async`-Körper auf die Runtime-Async-Konvention abgebildet wird. Die Bibliothek beschreibt nur das Feld, nicht den Ablauf.
- Die Sprache hat heute keine async-Syntax. Es gibt weder Schlüsselwort noch Parser-Punkt.

Schritte:
1. Syntax festlegen: `async func` und `await <Ausdruck>`.
2. Prüfen, ob `IsRuntimeAsync` für eine Methode mit Socordia-Körper gesetzt werden kann, mit einem Probe-Test gegen die Laufzeit.
3. Parser, AST und Codegen für `await`.
4. Fixture (Erfolgsfall) und Fehlerfälle (`await` außerhalb von `async`).

Abhängigkeit: keine harte. Die Phase ist unabhängig von den Unit-Regeln.

## Phase 8 – Type Tags (geplant, später)

Ziel: Compile-Time-Prüfungen an Typen binden, z. B. `NonZero i32` oder `Positive f32`. Ein Wert, der die Bedingung verletzt, ist ein Typfehler.

Standardmäßig sollen in der Basisbibliothek mehrere Tags verfügbar sein (z. B. `NonZero`, `Positive`, `NonNegative`).

Entschieden:
- Syntax: Tag als Präfix vor dem Typ (`NonZero i32`).
- Prüfung nur bei Compile-Zeit-Werten. Laufzeitwerte werden nicht geprüft und bekommen keinen Prüfpunkt. Ein Compile-Zeit-Wert, der die Bedingung verletzt, ist ein Compilerfehler.

- Zuweisbarkeit: Ein Tag-Typ ist dem Basistyp zuweisbar (`NonZero i32` → `i32`, eine sichere Verengung). Die Gegenrichtung (`i32` → `NonZero i32`) gilt nur für Compile-Zeit-Werte, die geprüft werden (`let x: NonZero i32 = 5;`). Ein Laufzeitwert ist ein Compilerfehler.

Offen: keine.

Abhängigkeit: Phase 7 (Standardbibliothek), da die Tags dort ausgeliefert werden.

## Phase 10 – Pattern Matching (geplant, später)

Ziel: Muster-Matching wie in C#, sowohl für Werte im Code als auch in Macros. In Macros soll direkt auf AST-Knoten gematcht werden können, ohne dass die Knotenstruktur von Hand geprüft wird.

Geplant:
- switch-Ausdruck mit Mustern (Konstante, Typ, Eigenschaft, Tupel, Bereich).
- is-Muster in Bedingungen, inklusive Bindung einer Variable (if (x is Call c)).
- Muster auf AST-Knoten in Macros, z. B. ein Muster auf einen Aufruf mit bestimmten Argumenten.

Offen (noch nicht entschieden):
- Welche Muster-Formen zuerst umgesetzt werden.
- Ob Muster-Matching auf Knoten über die Typen von AstNode oder über eine eigene Muster-Syntax für Macros läuft.
- Ob nicht erschöpfende Matches Fehler oder Warnungen sind.
## Phase 11 – Macros (geplant)

Ziel: Häufige Muster als Macros bereitstellen, die auf den vorhandenen `LexicalMacro`-Einträgen in `SocordiaC/Core/SyntacticMacros.cs` aufbauen.

Geplant:
- `guard(cond, else { ... })`: Frühes Verlassen, wenn die Bedingung nicht erfüllt ist.
- `unless(cond) { ... }`: Lesbares Gegenstück zu `if (!cond)`.
- `repeat(n) { ... }`: Führt den Block n-mal aus.
- `swap(a, b)`: Vertauscht zwei Variablen.
- `defer { ... }`: Führt Code am Ende des umgebenden Blocks aus.
- `using x = expr { ... }`: Gibt die Ressource nach dem Block automatisch frei.
- `let (a, b) = tuple`: Zerlegt ein Tuple in einzelne Variablen.
- `enum_to_string(E)`: Erzeugt eine Name-Funktion für Enum-Werte.
- `assert(cond, "msg")`: Laufzeitprüfung mit Meldung.
- `todo("msg")`: Platzhalter, der einen Compilerhinweis erzeugt.
- `dbg(expr)`: Gibt Ausdruck und Wert aus und liefert den Wert zurück.
- `match_node(node) { Pattern => ... }`: Musterprüfung direkt auf AST-Knoten. Hängt von [Phase 10](#phase-10--pattern-matching-geplant-später) ab.
- `static_assert(cond, "msg")`: Prüft eine Bedingung zur Compile-Zeit. Passt zu [Phase 8](#phase-8--type-tags-geplant-später) (Type Tags).
- `timeit { ... }`: Misst die Laufzeit des Blocks und gibt sie aus.
- `debug_only { ... }`: Kompiliert den Block nur im Debug-Build.
- `deprecated("msg")`: Markiert eine Funktion oder einen Typ als veraltet.
- `memoize`: Speichert Ergebnisse einer reinen Funktion zwischen.
- `nameof(x)`: Gibt den Namen eines Bezeichners als Text zurück.
- `with_lock(obj) { ... }`: Schützt den Block mit einer Sperre.

Offen (noch nicht entschieden):
- Reihenfolge der Umsetzung.
- Ob `defer` und `using` auf denselben Mechanismus zurückgreifen.

## Phase 12 – Sprachfeatures für vollständige .NET-Nutzung (geplant)

Ziel: Die Sprache soll die Fähigkeiten von .NET vollständig abdecken. Erweiterungsmethoden laufen über `implement` und sind daher nicht enthalten.

Wiederherstellen (Code existiert, ist aber auskommentiert):
- Properties mit `get`/`set`/`init`.
- Constructor und Destructor.
- Bitfield.
- `implement`-Blöcke (Grundlage für Erweiterungsmethoden).

Neue Features:
- Lambdas und Closures (`x => x + 1`, `Func<T>`, `Action`).
- Nullable Referenztypen (`T?`, `?.`, `??`, `??=`).
- Iteratoren (`yield return`, `yield break`).
- Records mit `with`-Ausdruck und Primärkonstruktor.
- Indexer (`this[int i]`).
- `using`-Deklaration ohne Block für `IDisposable`.
- Bereiche und Indizes (`..`, `^1`).
- Varianz bei Generics (`in`/`out`).
- Erweiterte Generic-Constraints (`new()`, `class`, `struct`).
- Default-Methoden in Interfaces.
- `ref struct`, `Span<T>`, `ref`-Locals.
- `readonly struct` und `readonly`-Member.
- Operatorüberladung allgemein. Teilweise vorhanden: Unit-Arithmetik. Fehlt: `operator`-Deklaration für eigene Typen.
- Attribute mit Parametern und Laufzeit-Zugriff (Reflection).
- `catch` mit `when`-Filter.
- Benannte Tuple-Elemente (`(x: 1, y: 2)`).

Offen (noch nicht entschieden):
- Reihenfolge. Die Wiederherstellungen sollten vor den Neuerungen stehen, weil die Tests darauf aufbauen.

## Bekannte Fehler (Compiler)

- [ ] **Präzedenz von `&&` und `||`:** `&&` hat dieselbe Präzedenz wie `==` und `+`, `||` eine höhere als `<`. `a == b && c != d` wird als `((a == b) && c) != d` gelesen. Bis zur Korrektur in `BinaryOpPrecedences` müssen Teilbedingungen geklammert werden.
- [ ] **`!` auf `bool`:** `if (!false)` meldet „Expected value of type System.Boolean, but got int“. Betrifft die Makros `assert` und `unless`.
- [ ] **`return` in `try`:** `try { return 1; } finally { … }` scheitert an der IR-Prüfung („Terminator must be last in its block“). Betrifft `defer` mit vorzeitigem `return`.
- [ ] **Untypisierte lokale Variable aus Aufruf:** `let x = f(); while (i < x) …` scheitert in Kombination mit Schleifen an der IR-Prüfung („Stored value must match the element stack type“). Betrifft `repeat` mit Aufruf-Argument.
- [ ] **Member-Zugriff und Instanzmethoden:** `a.b`, `x.Dispose()`, `Dictionary::new()` werden nicht kompiliert („Unsupported binary operator '.'“). Betrifft `use`, `with_lock`, `timeit` und `memoize` zur Laufzeit; die Expansion selbst ist korrekt.

- [ ] **Klassen erzeugen keine Ausgabe:** `class Point { x: i32; y: i32; }` führt zu keiner DLL (Exit 0, aber keine Datei). Bereits auf `e045dbb1` vorhanden, also nicht durch die Cilica-Umstellung verursacht.
- [ ] **`unit cm`-Parameter schlägt fehl:** `func unit(x: unit cm): none` führt zu `NullReferenceException`. Bereits auf `e045dbb1` vorhanden.
- [x] **Globale Variable wird nicht initialisiert (behoben):** Initialisierte Felder bekommen ihren Wert jetzt über einen statischen Konstruktor (`.cctor`) pro `Globals`-Typ. Vorher wurde nur ein Metadaten-Standardwert gesetzt.
- [x] **Enum-Werte beginnen bei 1 (behoben):** Nicht angegebene Werte werden ab 0 vergeben. Ursache: der Index zählte alle Kinder des Enums, nicht nur die Member.
