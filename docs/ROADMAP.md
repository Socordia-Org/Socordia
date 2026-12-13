  - Stand nach unit_group-Arbeit: Einheiten in Socordia.Base (SI) sind mit Gruppen verknüpft; Gruppen als Typ und Umrechnung auf die Basiseinheit laufen (Test `UnitGroup_ConvertsToBaseUnit`). Das Issue selbst bleibt offen, bis `Measurement::Parse` und der Module-Initializer umgesetzt sind.
# Socordia – Roadmap

Stand: 2026-12-11 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (29 offen, 19 geschlossen) und den Projektdateien der geklonten Repos.

Die übrigen Repos der Organisation (VSCode-Extension, learn, learn-solution, socordia-templates, socordia-org.github.io, Proposals) haben **keine offenen Issues**. Sie werden in den Phasen 2 und 3 nur für Upgrades berücksichtigt.

---

## Phase 2 – Dependency-Update und Upgrade auf .NET 11

Ziel: alle Projekte auf **net11.0** und alle NuGet-Pakete auf den aktuellen stabilen Stand. Cilica braucht .NET 10+, deshalb ist dieser Schritt Voraussetzung für Phase 3.

### 2.1 Hartkodierte Zielframeworks (offen)

Offen, weil die Dateien nicht im lokalen Arbeitsstand liegen:

| Datei | Aktuell | Ziel |
|---|---|---|
| `socordia-templates/socordia-templates.csproj` | net9.0 | net11.0 |
| `learn-solution/Solution/Solution.scsproj` | net9.0 | net11.0 |

### 2.2 NuGet-Pakete

Die aktuellen Versionen müssen beim Update gegen NuGet geprüft werden. Auffällig sind:

- **Veraltete Legacy-Pakete (4.3.x / preview):** `System.Runtime 4.3.1`, `System.Runtime.Experimental 7.0.0-preview.2.22152.2`, `System.Resources.ResourceManager 4.3.0`, `System.IO.FileSystem.Primitives 4.3.0`. Diese sind mit net11.0 meist überflüssig und sollten entfernt werden.
- **Unbestimmte Version:** `Microsoft.TemplateEngine.Tasks Version="*"` in `socordia-templates`. Auf feste Version pinnen.
- **Veraltet:** `OmniSharp.Extensions.LanguageServer 0.19.9`, `Microsoft.Build 17.12.6`, `Microsoft.Build.Utilities.Core 17.12.6`, `Microsoft.SourceLink.GitHub 8.0.0`, `System.Composition(.Hosting) 9.0.0`, `System.ComponentModel.Composition 9.0.0`.
- **Tests:** `Microsoft.NET.Test.Sdk 17.12.0`, `MSTest.TestAdapter/TestFramework 3.6.3`, `coverlet.collector 6.0.2`.
- **Compiler-Abhängigkeiten:** `Loyc.Syntax 30.1.3`, `LeMP 30.1.3`, `Flo 0.3.0`, `Furesoft.Core.CodeDom.* 1.0.49`, `CommandLineParser 2.9.1`, `Newtonsoft.Json 13.0.3`.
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

- [ ] Optimierung auf betroffene Methoden beschränken (offen: Optimierungsstufen werden derzeit für die gesamte Ausgabe angewendet)
- [ ] Build in Release-Modus prüfen und Laufzeitverhalten der optimierten Ausgabe mit Tests validieren (offen)

## Phase 4 – Offene Issues (Socordia-Org/Socordia)

Sortiert nach Bereich. Die Issues mit „is implemented“ im Titel sind teilweise Tracking-Issues, die nach Prüfung geschlossen werden können.

### 4.1 Sprachfeatures (Compiler)

- [ ] #223 Add params parameter
  - Geplante Syntax: `func hello(x: i32, ...f32) {}`. Ein Aufruf `hello(1, 2.0, 3.0)` sammelt die überzähligen Argumente in einem Array `f32[]`.
  - Plan (noch nicht umgesetzt): (1) Lexer: Token `...` (`Ellipsis`), damit `..`-Ranges unberührt bleiben. (2) Parser: `...T` ohne Namen als params-Parameter, Flag `IsParams` in `ParameterDeclaration`. (3) Deklaration: Der Parameter wird als `T[]` deklariert und die Funktion in einer Liste `ParamsFunctions` vermerkt. (4) Aufruf: Vor der Kandidatensuche die überzähligen Argumente in ein Array packen (Muster wie `CreateArrayLiteral`), und die Argumentanzahl gegen die festen Parameter prüfen.
  - Offene Entscheidung: `ParamArrayAttribute` statt eigener Liste, damit auch Aufrufe aus einer anderen Kompilation funktionieren. Vorerst nur innerhalb einer Kompilation.
- [ ] #222 Add out parameter to functions
- [ ] #207 Make primary ctor working
- [ ] #208 generate a copy ctor like C# records does
- [ ] #210 generate Deconstruct for classes/structs
- [ ] #182 Define multiple variables with one single line (Feature)
- [ ] #183 Is Pattern for ranges (Feature)
- [ ] #218 working unit of measure types
  - Geprüft (Stand dieses Commits): Ein Literal `11<kg>` bricht in der IR-Prüfung ab (`Argument 0 must match the parameter type`). `Measurement::Parse` und ein Module-Initializer existieren nicht. Offen.
  - Ursachenanalyse: Der Typ der Einheit (CollectUnitsListener) und der .ctor(this, value) sind konsistent (beide valueType aus node.Type). CreateUnitLiteral ruft unit.FindMethod(".ctor") ohne Überladungsprüfung auf und konvertiert den Wert mit ConvertInst nach valueField.Type. Der fehlschlagende Aufruf ist noch nicht im IR isoliert; das ist der nächste Schritt.
  - Noch offen: Parse-Symbol pro Einheit, Registrierung im Module-Initializer, Measurement::Parse.
- [ ] #220 implement decimal type use (Feature)
- [ ] #219 add module initializer (Feature)
- [ ] #217 add metrices

### 4.2 Umgesetzte Sprachkonstrukte (prüfen und ggf. schließen)

- [ ] #195 for loop is implemented
- [ ] #196 extension methods are implemented
- [ ] #197 unit of measure types are implemented
- [ ] #198 classes, structs, unions are implemented
- [ ] #199 free functions are implemented
- [ ] #200 global variables are implemented
- [ ] #201 discriminated union is implemented
  - [ ] Gleichheit (`Equals`/`GetHashCode`) für Socordia-DUs implementieren
  - [ ] Mustervergleich (`switch`) über Socordia-DUs
  - [ ] Abgleich mit C#-Union-Metadaten (Attribute, Signaturen) als Testgruppe
  - Hinweis: Die C#-`case`-Syntax ist im .NET-11-SDK noch nicht verfügbar. Socordia behält seine eigene Syntax (`type X = | Name(feld: typ)`).
- [ ] #203 Ranges are implemented
- [ ] #204 member functions are implemented
- [ ] #205 interfaces are implemented
- [ ] #206 Ctor and dtor are implemented
  - `constructor`, `destructor` und `finalizer` werden geparst und als `.ctor`, `dtor` und `Finalize`-Override emittiert (Tests `Constructor_IsEmittedAsCtor`, `Destructor_IsAnOrdinaryCallableMethod`, `Finalizer_OverridesFinalize`).
  - `Type::new(...)` erzeugt eine Instanz über den passenden `.ctor`, und `Type::Member(...)` ruft ein statisches Member auf (Tests `New_CreatesAnInstance`, `StaticMember_IsCalledOnTheType`).
  - Offen: Ein Konstruktor kann noch keine Felder zuweisen, weil Typ-Felder und Member-Zugriff (`a.X`) fehlen (siehe #204).
- [x] #209 operator overloading is implemented
  - `operator func <name>` in `implement <Typ>` wird als statische `op_*`-Methode mit `SpecialName` emittiert (`OperatorNames`, Test `Operator_IsEmittedUnderItsCilName`), und der Lookup `TryGetOperator` übergibt die Operanden.
  - Typ-Member (Felder), Member-Zugriff (`a.X`) und generierte Konstruktoren (`Typ::new(...)`) stehen; damit lässt sich ein Operatorwert aufbauen. End-to-End geprüft: `a + b` ruft `op_Addition` auf, `FieldAccessTests` und `InstanceMethodTests` sind grün.

### 4.3 Infrastruktur und Tooling

- [ ] #202 vs code extension is ported to new ast (betrifft VSCode-Extension)
- [ ] #214 All nodes have their source location saved
- [ ] #215 Compiler debugging options

## Hinweise

- Die 19 geschlossenen Issues sind nicht aufgeführt. Die Liste oben enthält nur offene Punkte.
- Die Issue-Zusammenfassung stammt von den Titeln. Die Beschreibungen wurden nicht einzeln gelesen.

## Phase 5 – Compiler-Kompatibilitätstests (in Arbeit)

- [ ] **Offen:** src/SocordiaC und Socordia.Build.Tasks referenzieren LanguageSdk.Templates.Core über einen relativen Pfad außerhalb des Repos (..\..\..\LanguageSdk.Templates). Das ist nicht portabel. Der Fork muss als Paket veröffentlicht oder per Submodule eingebunden werden.
- [ ] Metadaten-Vergleich mit einer C#-Referenz (Typen, Methoden, Signaturen) als zweite Testgruppe.
- [ ] IL-Vergleich mit einem Disassembler (z. B. ICSharpCode.Decompiler) als dritte Testgruppe.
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

Umgesetzt: Die Module `Socordia.Base`, `Socordia.Base.Units`, `Socordia.Base.Macros` und `Socordia.Base.Mixins` werden standardmäßig importiert. Ein Programm, das die Basisbibliothek referenziert, nutzt deren Units, Regeln, Makros und Mixins ohne `import` und ohne `--reference-namespace`. Mit `--no-default-imports` lässt sich das abschalten.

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
- Operatorüberladung allgemein. Teilweise vorhanden: Unit-Arithmetik und die Operator-Deklaration (`operator func add` in `implement` wird zu `op_Addition`). Fehlt: Felder, Konstruktion und Member-Zugriff an eigenen Typen, sodass ein Operator noch nicht aufgerufen werden kann.
- Attribute mit Parametern und Laufzeit-Zugriff (Reflection).
- `catch` mit `when`-Filter.
- Benannte Tuple-Elemente (`(x: 1, y: 2)`).

Offen (noch nicht entschieden):
- Reihenfolge. Die Wiederherstellungen sollten vor den Neuerungen stehen, weil die Tests darauf aufbauen.

## Phase 13 – Mixins (geplant)

Ziel: Ein Typ bindet Mixins mit `includes` ein, und Nutzer deklarieren eigene Mixins mit `mixin`. Die Sprache selbst ist in `learn/mixins.md` dokumentiert (Syntax, Grammatik, Expansionsschritte, Diagnosen, Standardmixins); hier steht die Umsetzung.

Ausgangslage: `includes` ist seit langem dokumentiert, im Compiler aber unbekannt – `TokenType` kennt weder `mixin` noch `includes`. Einziges Überbleibsel ist `CommonIR.GenerateGetHashCode`, das nirgends aufgerufen wird.

Die Phase baut auf [Phase 11 – Macros](#phase-11--macros-geplant) auf: Mixin-Parameter nutzen dieselben Kinds (`expr`, `name`, `type`, `block`) wie Makro-Parameter, und Mixin-Quelltext reist wie Makro-Quelltext über `MacroLibAttribute` in referenzierten Bibliotheken.

- [x] **Schritt 1 – Syntax und AST**
  - `TokenType`: `[Keyword("mixin")] Mixin`, `[Keyword("includes")] Includes`.
  - `AST/Declarations/MixinDeclaration.cs` (Signatur, Parameter, `for`-Liste, `requires`-Liste, Mitglieder) und `AST/Expressions/MixinReference.cs` (Name + Argumente).
  - `ParsePoints/Declarations/MixinDeclarationParser.cs`; `includes`-Klausel in `ClassDeclarationParser` und `StructDeclarationParser`.
  - Rollout: zunächst `class` und `struct`; `union`, `enum`, `interface` und `implement … includes …` folgen in Schritt 2, sobald der Expander steht. Der Parser soll die Klausel deshalb von Anfang an für alle Typdeklarationen lesen und nur die Anwendung begrenzen.
  - Abnahme: `CompilerCompatibility.Tests` parst ein Fixture mit `mixin`-Deklaration, `includes A, B(arg: true)` und `implement T includes A`, ohne Parserfehler.

- [x] **Schritt 2 – Expansion**
  - `Mixins/MixinExpander.cs` (Sammeln, Auflösen, Argumente binden, `SELF` ersetzen, neu parsen) und `Stages/MixinExpansionStage.cs`, in `Driver.cs` **vor** `MacroExpansionStage` registriert – so können die generierten Mitglieder selbst Makros nutzen.
  - `implement SELF { … }` wird zu `implement <Ziel> { … }`, `implements`-Namen werden an die Schnittstellenliste des Ziels gehängt, Annotationen an das Ziel.
  - Nach der Expansion sind die erzeugten Mitglieder gewöhnliche Deklarationen; `ValidationStage`, `CollectTypesStage`, `ImplementInterfacesStage` und der Emitter bleiben unverändert.
  - Reihenfolge: Mixins werden in Deklarationsreihenfolge angewandt, verschachtelte `includes` zuerst, Zyklen sind ein Fehler.
  - Konflikte: ein selbst deklariertes Mitglied gewinnt gegen ein generiertes; zwei Mixins mit derselben Signatur sind ein Fehler.
  - Abnahme: `class Point includes Equality` enthält nach der Expansion einen `implement Point`-Block mit den Mitgliedern; `MixinTests` prüft Mitglieder, Schnittstellen, Annotationen, Felder, Argumente und die beiden Fehlerfälle. Die Prüfung in den Metadaten der Ausgabe folgt, sobald Klassen Ausgabe erzeugen (siehe „Bekannte Fehler“).
  - Offen aus diesem Schritt: `$`-Platzhalter in Namens- und Typposition (der Parser kennt `$` nur in Ausdrücken), `implement … includes …`, und das Entfernen der Mixin-Deklarationen aus dem Baum beim Editor (Parameter `keepDeclarations`).

- [x] **Schritt 3 – Diagnosen und `requires`**
  - Unbekanntes Mixin, falsche Typart (`for`), nicht erfülltes `requires` (Schnittstelle fehlt oder Mitglied fehlt), Konflikt zwischen zwei Mixins, Zyklus, falscher Argument-Kind.
  - `requires`-Prüfung erst nach `CollectTypesStage` (neue `ValidateMixinsStage`), weil sie Typwissen braucht; die syntaktische Expansion bleibt davor.
  - Meldungen wie in `learn/mixins.md` dokumentiert.

- [x] **Schritt 4 – LSP**
  - `TextDocumentSyncHandler.ParseDocument` um `MixinExpander` erweitern, damit Hover, Completion und Definition generierte Mitglieder sehen (analog zur Makro-Expansion).
  - Nach `includes` nur Mixins vorschlagen, die laut `for` zur Typart passen.
  - Generierte Mitglieder tragen im `Tag` die Mixin-Deklaration, und der Expander löscht ihre Spans: die Positionen zeigen sonst in den Mixin-Quelltext und damit an eine falsche Stelle im Dokument. Umgesetzt ist `Tag`, offen ist Hover/Definition **auf** einem generierten Mitglied (der Name des Mixins in `includes` springt bereits zur Deklaration).

- [ ] **Schritt 5 – Standardmixins**
  - `Socordia.Base/Mixins` enthält `Equality.scs`, `EqualityBy.scs`, `Hashing.scs`, `Comparable.scs`, `Ordering.scs`, `Tolerance.scs`, `Arithmetic.scs`, `Aggregates.scs`, `Ranging.scs`, `Increment.scs`, `Identified.scs`, `Versioned.scs`, `Copy.scs` und `Disposable.scs`. Alle sind über `$fields` feldunabhängig; `StandardMixinTests` kompiliert die Mixin-Quellen mit einem Fixture und ruft die erzeugten Mitglieder auf (Werte, Operatorverhalten, Feldkopie).
  - `Disposable` deklariert `implements System.IDisposable;` im Mixin-Rumpf und erzeugt ein `Dispose`, das `$fields { $field.Dispose(); }` auf jedes Feld weiterleitet. Der Mixin-Expander hängt die Schnittstelle an den Zieltyp, `ImplementInterfacesStage.ImplementMembers` markiert das erzeugte `Dispose` als `virtual final newslot`, und die Runtime mappt es auf `IDisposable.Dispose`. `DisposableMixinTests` prüft Interface, Mapping und dass der Aufruf wirklich beim Feld ankommt (dessen `Dispose` wirft).
  - `$fields { … }` ist Teil des Expanders (`RepeatPerField`, `MatchingBrace`, `FieldsOf`) und in `learn/mixins.md` dokumentiert; `PlaceholderStatementParser` hält `$name`, `$name.Mitglied` und `$name(...)` als Anweisung parsebar.
  - `$fields(", ") { … }` setzt zwischen die Wiederholungen ein Trennzeichen, sodass daraus eine Liste für einen Aufruf oder ein Array wird; `Copy` baut damit `SELF::new(X, Y, …)`. Der Parser überspringt den Block roh (`Parser.SkipPlaceholderArguments`), weil sein Inhalt keine Anweisung des Dokuments ist.
  - `PlannedFields` sammelt die Felder aller Mixins der Klausel vor der Expansion, damit ein Rumpf mit `$fields` auch die Felder sieht, die ein anderer Mixin erst hinzufügt – die Reihenfolge in `includes` spielt damit keine Rolle.
  - Ein Mixin kann Properties einführen: `prop IsZero: bool { get { … } }` im `implement SELF`-Block wird zu `get_IsZero` am Ziel, und `Aggregates` nutzt das für `IsZero`. Der Expander behandelt die Property wie jedes andere Mitglied (`KeyOf`/`Describe` kennen sie), der Emitter legt die Accessoren an, und `instance.Prop` sowie `instance.Prop = value` laufen über Getter und Setter.
  - Drei Kurzformen gehören dazu: `prop X: T => ausdruck;` (nur Getter, Rumpf ist der Ausdruck; `->` wird ebenso akzeptiert), `prop X: T { get; set; }` (Auto-Property) und gemischte Accessoren wie `{ get { … } set; }`. Ein Accessor ohne Rumpf bekommt ein privates Feld `<X>k__BackingField`, das der Collector anlegt und in dessen Rumpf er liest bzw. schreibt – die Property wird damit wie eine von Hand geschriebene übersetzt.
  - Offen: `Serialize.scs` (braucht Properties und eine Zahl-zu-String-Konvertierung).
  - Nicht möglich, solange die Sprache sie nicht hergibt (siehe „Bekannte Fehler“, in `learn/mixins.md` tabelliert): `ToString`/`DebugPrint`/`Serialize` (keine Strings) und die BCL-Schnittstellen `IEquatable<T>`, `IComparable<T>` und `IComparable` (Generics, `obj`-Cast).
  - `System.HashCode` ist als Bauplatz für `GetHashCode` vorgesehen, aber `HashCode::Add<T>` und `HashCode::Combine` sind generisch und damit nicht aufrufbar; `Hashing` mischt die Felder deshalb selbst (`17`, `* 31`, `+`).
  - `Hashing` deklariert `GetHashCode` als `override`, sodass die Methode `System.Object.GetHashCode` ersetzt und eine Hashtabelle sie aufruft (`StandardMixinTests.GetHashCode_OverridesTheRuntimeMember`). Der ungenutzte Bauplatz `CommonIR.GenerateGetHashCode` ist damit entfernt.
  - Transport für Bibliotheken: Der Mixin-Quelltext reist wie der Makro-Quelltext im `MacroLibAttribute` (`Driver.AddLibrarySource`), und `MixinExpansionStage` liest die Deklarationen referenzierter Bibliotheken über `ReferencedMacroSources`. `DefaultImportTests.BaseMixin_IsUsableThroughTheReference` prüft, dass ein Programm die Mixins der Basisbibliothek nutzt, ohne deren Quellen erneut zu übersetzen. Ein `import` ist dafür nicht nötig: `Socordia.Base.Mixins` steht wie `Socordia.Base`, `Socordia.Base.Units` und `Socordia.Base.Macros` in `DriverSettings.DefaultImports`, und die Auflösung eines Mixins läuft ohnehin über den einfachen Namen aus allen gesammelten Deklarationen. Ohne Referenz auf die Bibliothek meldet `includes Equality` weiterhin „Mixin 'Equality' is not known.“

Offen (noch nicht entschieden):
- Ob ein `mixin` generisch werden soll; die Sprache hat derzeit keine Typparameter, also entfällt es vorerst.
- Ob `requires` auch Signaturen prüft (Mitglied vorhanden) oder zunächst nur Schnittstellen.
- Reihenfolge gegenüber [Phase 12](#phase-12--sprachfeatures-für-vollständige-net-nutzung-geplant): Mixins brauchen keine Member-Zugriffe zur Laufzeit, sind also unabhängig. Sinnvoll ist Schritt 1–3 direkt nach den Makros, Schritt 5 erst, wenn Klassen Ausgabe erzeugen (siehe „Bekannte Fehler“).

## Bekannte Fehler (Compiler)

- [ ] **Property ohne Metadaten-Eintrag:** Eine Property wird über ihre Accessoren (`get_X`, `set_X`) emittiert, aber nicht als Property-Zeile in den Metadaten: `Cilica.AsmIO.PropertyDef` hat nur einen internen Konstruktor, und `TypeDef` bietet keine Methode, eine Property anzulegen. Für Socordia-Code ist die Property vollständig nutzbar; ein C#- oder Reflection-Consumer sieht nur `get_X`/`set_X`. Behoben werden kann das erst mit einer öffentlichen API in Cilica.

- [x] **Schnittstelle mit einem Mitglied:** Behoben – `CollectInterfacesListener` legt jedes Mitglied als `Public | Virtual | Abstract | HideBySig | NewSlot` auf der Schnittstelle an (ohne Rumpf), und `CollectFunctionsListener` überspringt es, statt es als statische Methode in den Globals-Typ zu legen und in `CompileFunctionsStage` an `node.Children[1]` zu scheitern. `ImplementInterfacesStage.ImplementMembers` markiert die passende Methode des implementierenden Typs als `Virtual | Final | HideBySig | NewSlot`; die Runtime baut daraus die Zuordnung (kein MethodImpl-Eintrag nötig). Ein Aufruf über eine Interface-Variable geht als `CallVirt` (`CallExpressionListener`). Geprüft mit `InterfaceTests`: `IShape.Area` ist abstrakt und virtual, `Square.Area` ist über die Schnittstelle gemappt, `areaOf(shape)` liefert 36 und 81, und `implements System.IDisposable` lädt samt `Dispose`-Mapping.

- [x] **Fehlendes Makro-Argument:** Behoben – ein Parameter darf jetzt einen Default tragen (`macro assert(condition: bool, message: string = "assertion failed")`), ein Aufruf darf ihn weglassen, und der Expander setzt die Konstante ein. Ein fehlendes Argument ohne Default wird weiterhin am Aufruf gemeldet. Damit übersetzt `Socordia.Base`, und die fünf `DefaultImportTests` laufen grün.
- [x] **`unit`-Variable aus einer Zahl:** Behoben in `Socordia.Base/Units/SI.scs` – `let x: unit A = 1.0;` war die alte Syntax; ein Unit-Wert entsteht als `1.0<A>`. Dieselbe Datei rief `assert` ohne `#` auf, was ein Makro nie trifft.

- [ ] **Generische Typnamen:** `GenericTypeName` wird geparst, aber nirgends aufgelöst; `implements System.IEquatable<Point>` kompiliert und erzeugt trotzdem keine Schnittstelle. Deshalb sind die generischen BCL-Schnittstellen und `System.HashCode.Add<T>`/`Combine` nicht nutzbar.
- [x] **`override` erzeugt keine virtuellen Methoden:** Behoben – `CollectImplementationsListener.CreateMethod` setzt für einen Member mit `Modifier.Override` `Virtual` und `HideBySig`, aber kein `NewSlot`. Damit ersetzt die Methode den Slot des Basistyps, statt einen eigenen zu belegen: `override func GetHashCode() -> i32` überschreibt `System.Object.GetHashCode` und wird über eine `object`-Referenz aufgerufen (Test `OverrideTests`). Auf einem `static`-Member wird `override` ignoriert, weil es dort keinen Slot zu ersetzen gibt. `Hashing` nutzt das jetzt. Eine Property trägt das Flag noch nicht: ihre Accessoren entstehen in `CreateAccessor` ohne `Virtual`, was sich erst prüfen lässt, wenn die Sprache ein `virtual`-Member kennt.
- [ ] **`as` von `obj`:** `other as Point` führt zur IR-Meldung „typeL == typeR || …“; `System.IComparable` mit `CompareTo(other: obj)` ist damit nicht implementierbar.
- [x] **`default` ohne Typangabe:** Behoben – `Utils.CreateValue` nimmt einen erwarteten Typ entgegen, und `VariableDeclarationListener` (deklarierter Typ) sowie `ReturnStatementListener` (Rückgabetyp) geben ihn an `CreateDefault` weiter. `default(Type)` scheiterte an `TryGetOperator(\"default\", out method)` ohne Argumente, was in `OperatorOverloadingHelpers` bei jeder Typplatzahl außer 1 wirft; der Operator bekommt jetzt den Typ als Argument. `DefaultLiteralTests` prüft beide Formen. Für einen Referenztyp ist das Ergebnis `none` – und da ein Socordia-Struct als Klasse emittiert wird, auch für ein Struct (siehe „Konstruktor an einem Struct deklariert“).
- [x] **`T::new()` auf einem Wertetyp:** Behoben – `CallExpressionListener.CreateStaticExternalCall` liefert für `T::new()` ohne Argumente auf einem Wertetyp den Standardwert (`CreateDefaultOf`), weil die Laufzeit für ein Struct ohne parameterlosen Konstruktor genau das tut. Eine fehlende Entsprechung meldet der Aufruf jetzt als Fehler, statt als `null`-Wert weiterzulaufen: `CallInstruction` ist `Value?`, und `Utils.CreateCall` steht mit `none` ein. `System.HashCode::new()` und `System.DateTime::new()` übersetzen.

- [x] **`if` nahm den falschen Zweig:** `IfStatementListener` negierte die Bedingung vor `ForkIf`, das ohnehin bei wahrer Bedingung abzweigt. Dadurch lief der Rumpf bei falscher Bedingung, `else` bei wahrer, und der `!`-Check eines Parameters warf für jedes Argument außer `none`. Behoben, samt `ConditionTests`.
- [x] **Bedingung als Aufruf:** `if (f(x))` und `while (f(x))` scheiterten an der IR-Prüfung, weil die aufgerufene Instruktion nicht an den Block gehängt wurde. Behoben in `IfStatementListener`, `WhileStatementListener` und `DoWhileStatementListener`.
- [x] **Präzedenz von `&&` und `||`:** Behoben – `BinaryOpPrecedences` und `UnaryOpPrecedences` sind als durchgehende Tabelle nach C#-Vorbild neu gesetzt (höhere Zahl bindet fester: `.` 14, `::` 13, `**`/`^` 12, `*`/`/`/`%` 11, `+`/`-` 10, `..` 9, `as` 8, Vergleiche 7, `==`/`!=` 6, `&`/`|` 5, `&&`/`and` 4, `||`/`or` 3, `|>` 2, Zuweisungen 1; unäre Operatoren ab 15). `a == b && c != d` liest sich jetzt als `(a == b) && (c != d)`, `a || b && c` als `a || (b && c)`. `BooleanOperatorTests` hält das fest.
- [x] **`&&` und `||` waren keine Operatoren:** Behoben – beide sind jetzt kurzschließend übersetzt (`Utils.Values.CreateShortCircuit`): die linke Seite wird in eine lokale Kopie gelegt, `ForkIf` prüft sie, und die rechte Seite wird nur innerhalb des Zweigs übersetzt. `value != 0 && 100 / value > 10` teilt deshalb nicht durch null. Die Wortformen `and` und `or` sind dieselben Operatoren. `BooleanOperatorTests` prüft Wahrheitstafel, Kurzschluss und Gruppierung.
- [x] **`!` auf `bool`:** Behoben – `!x` wurde als bitweises `Not` übersetzt und war damit ein `int`, das eine Bedingung nicht akzeptiert. Für `bool` ist es jetzt `x == false`, für ganze Zahlen bleibt es das bitweise `Not`. Betraf die Makros `assert` und `unless`.
- [x] **`!=` auf `string`:** Behoben – `a != b` verglich den Inhalt und negierte das Ergebnis mit demselben bitweisen `Not`, also war das Ergebnis ein `int` und `if (a != b)` scheiterte („Expected value of type System.Boolean, but got int"). `a == b` funktionierte. Die Negation ist jetzt ebenfalls ein Vergleich. Betraf `Equality` mit einem `string`-Feld.
- [x] **Konstante Bedingung mit `return`:** Behoben – `BodyCompilation.ListenWithLocation` überspringt eine Anweisung, wenn der Block bereits durch `return`, `throw`, `break`, `continue` oder einen Sprung beendet ist; `BlockStatementListener` beendet die Schleife über die Anweisungen eines Blocks genauso. `if (!false) { return 1; } return 0;` übersetzt damit, und die tote Anweisung wird nicht hinter den Terminator geschrieben. `ConditionTests.ConstantCondition_KeepsTheBranchThatRuns` hält den Fall fest.
- [x] **`else` lief im `then`-Zweig mit:** Behoben – `IfStatementListener` legte den `else`-Rumpf in den Block *nach* dem `if`. Ein `then`-Zweig, der nicht zurückkehrte, fiel damit in den `else`-Rumpf: `if (c) { x = 1; } else { x = 2; }` ergab für `c == true` den Wert `2`. Jetzt bekommt jeder Zweig einen eigenen Block (`then`, `else`, `after`); ein Zweig, der nicht endet, springt nach `after`. Enden beide Zweige, bekommt `after` einen nicht erreichbaren `return` als Terminator. `ConditionTests.Else_RunsOnTheFalsePathOnly`, `BothBranchesReturn_LeaveTheCodeAfterTheIfUnreachable` und `BranchThatFallsThrough_ReachesTheCodeAfterTheIf` halten das fest.
- [ ] **`return` in `try`:** `try { return 1; } finally { … }` scheitert an der IR-Prüfung („Terminator must be last in its block“). Betrifft `defer` mit vorzeitigem `return`. Ein `try` hat keinen eigenen Listener: der Rumpf und der `finally`-Block werden als gewöhnliche Blöcke übersetzt, sodass `finally` beim Durchfallen am Ende läuft, bei einem vorzeitigen `return` aber hinter dem Terminator stünde. `BodyCompilation.RunsOnTheWayOut` hält den `finally`-Block bewusst von der Reachability-Prüfung aus, damit der Fehler gemeldet wird, statt den Block stillschweigend zu verschlucken.
- [ ] **Untypisierte lokale Variable aus Aufruf:** `let x = f(); while (i < x) …` scheitert in Kombination mit Schleifen an der IR-Prüfung („Stored value must match the element stack type“). Betrifft `repeat` mit Aufruf-Argument.
- [ ] **Member-Zugriff und Instanzmethoden:** `a.b`, `x.Dispose()`, `Dictionary::new()` werden nicht kompiliert („Unsupported binary operator '.'“). Betrifft `use`, `with_lock`, `timeit` und `memoize` zur Laufzeit; die Expansion selbst ist korrekt.

- [ ] **Klassen erzeugen keine Ausgabe:** Nein – `class Point { let X: i32; let Y: i32; }` erzeugt eine DLL. Der alte Eintrag beruhte auf `class Point { x: i32; }`, also einer Deklaration ohne `let`; das ist ein Syntaxfehler („Unexpected type member x“) und kein Ausgabeproblem. Der Eintrag bleibt nur als Notiz für den nächsten, der darüber stolpert.
- [ ] **`unit cm`-Parameter schlägt fehl:** `func unit(x: unit cm): none` führt zu `NullReferenceException`. Bereits auf `e045dbb1` vorhanden.
- [x] **`implement` in einer Datei mit `module`:** Behoben – `Utils.GetTypeFromNode` sucht den Typ eines `implement`-Blocks auch im Namespace seines Moduls (`FindInModuleByName`). `ModuleImplementationTests` hält den Fall fest. Ohne `module`-Deklaration kompilierte dieselbe Datei schon vorher.
- [x] **Struct ohne parameterlosen Konstruktor:** Behoben – `CollectTypesStage` gibt jedem `StructDeclaration` zusätzlich zum Konstruktor über die Felder einen parameterlosen, wenn keiner deklariert ist. `Type::new()` baut damit die Instanz mit genullten Feldern. `CommonIR.GenerateEmptyCtor` nimmt für einen Wertetyp jetzt `this` als managed pointer, wie es `GenerateCtor` schon tat. `StructConstructorTests` und `FieldAccessTests.StructWithoutConstructor_GetsTheGeneratedOne` halten das fest.

- [ ] **Konstruktor an einem Struct deklariert:** `struct Sized { let W: i32; }` mit `implement Sized { constructor(w: i32) { W = w; } }` scheitert an der IR-Prüfung („obj == null || obj.ResultType.IsPointerOrObject()“). Ursache: Ein Struct wird als Wertetyp angelegt (`SysTypes.ValueType`), sodass ein Feld-Store einen Zeiger auf `this` verlangt; der Empfänger einer deklarierten Member-Funktion ist aber `TypeSig(target)` als Referenz. Würde man den Empfänger generell auf byref umstellen, brechen alle Aufrufe auf Struct-Instanzen („Argument 0 must match the parameter type“), weil der Aufrufer den Wert lädt. Nötig ist ein durchgängiges Modell: entweder Structs als echte Wertetypen (dann Aufrufe über Adressen) oder als Klassen (dann `IsValueType` überall falsch). Betrifft auch `let p: Point = default;`, das deshalb `null` ergibt.
