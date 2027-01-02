# Implementiert

Die Punkte aus den Roadmaps, die umgesetzt sind. Sie stehen hier, damit die Roadmaps nur noch offene Arbeit zeigen.

## Makrosystem

## Phase M1 – Falscher Code und verschluckte Fehler (P0)

- [x] **M1.1 `memoize` befüllt den Cache nie.** `ExpandMemoize` fügt nur den Lookup ein. Außerdem wird der Cache mit `= 0` statt mit einem neuen `Dictionary` initialisiert.
  - Umsetzung: Jedes `return x;` im Funktionskörper durch `let __r = x; cache[p] = __r; return __r;` ersetzen. Den Cache mit `new Dictionary<K, V>()` initialisieren.
  - Test: Eine Funktion mit Zähler wird zweimal mit demselben Argument aufgerufen, der Körper läuft nur einmal.
- [x] **M1.2 Fehler beim Parsen von Templates und Argumenten weitergeben.** `ParseTemplate`, `ParseExpression`, `ParseBlockStatements`, `ExpandUse`, `ExpandNameof`, `ExpandMemoize` und `ExpandEnumToString` ignorieren `unit.Messages`. Zugriffe wie `.First()` oder `Children[0]` können werfen.
  - Umsetzung: Eine gemeinsame Hilfsmethode `ParseFragment(...)`, die Meldungen an `_messages` und den Aufrufknoten hängt und bei Fehlern `EmptyNode` liefert.
  - Test: Ein Makro mit syntaktisch kaputtem Template meldet einen Fehler statt einer Exception.
- [x] **M1.3 Argumente nur einmal auswerten.** `$x` wird bei jeder Verwendung neu eingesetzt. `#repeat(next()) { … }` ruft `next()` in jedem Durchlauf auf.
  - Umsetzung: Ein Argument, das kein Identifier und kein Literal ist und mehr als einmal verwendet wird, vorab in einen hygienischen Local binden (`let __arg_N = …;`). Parameter der Art `expr` und `name`, die bewusst textuell eingesetzt werden, bleiben ausgenommen.
  - Offen: Ob `swap(a, b)` mit L-Werten wie `arr[i()]` einen eigenen Mechanismus braucht, etwa eine Parameterart `lvalue`.
- [x] **M1.4 `defer` auch bei vorzeitigem Verlassen ausführen.** Ein `return`, `throw` oder `break` vor dem Blockende überspringt den verschobenen Code.
  - Umsetzung: Den Rest des Blocks nach `defer` in `try { … } finally { deferred }` einbetten, mehrere `defer` verschachtelt in umgekehrter Reihenfolge. Damit nutzen `defer` und `use` denselben Mechanismus (offener Punkt aus Phase 11).

## Phase M2 – Semantik und Diagnosen (P1)

- [x] **M2.1 Kollisionsfreie Hygiene.** Der Suffix `__tmp_1` kann mit Nutzercode kollidieren, und Template-Locals ohne `__`-Präfix werden gar nicht umbenannt.
  - Umsetzung: Alle Locals im Template umbenennen und einen Namen verwenden, den der Lexer für Nutzer nicht zulässt (z. B. `tmp$m1`).
- [x] **M2.2 `deprecated` unabhängig von der Reihenfolge.** Ein Aufruf vor der Deklaration oder in einer früheren Datei bekommt keine Warnung. Außerdem prüft `WarnDeprecatedCalls` nur direkte Kinder.
  - Umsetzung: Markierungen schon in `Collect` einsammeln und die Warnungen in einem eigenen Durchlauf nach der Expansion erzeugen.
- [x] **M2.3 Diagnosen mit Position.** `AddError` nutzt `Message.Error(message)` ohne `TextFilePosition`.
  - Umsetzung: Die Position des Aufrufs mitgeben. Bei Fehlern in einer Expansion einen Hinweis „expandiert aus `#name` in Zeile …“ anhängen.
- [x] **M2.4 Doppelte Makronamen melden.** `Collect` überschreibt still. Lokale Makros und Makros aus Bibliotheken verdrängen sich gegenseitig.
  - Umsetzung: Ein doppelter Name in derselben Kompilation ist ein Fehler. Ein gleichnamiges Makro aus einer Bibliothek ist ein Fehler, egal auf welcher Seite; der Name ist belegt.
- [x] **M2.5 Block-Parameter über den Typ erkennen.** Heute ist nur der Name `body` ein Block. `macro foo(b: block)` funktioniert nicht, und ein normaler Parameter `body` wird falsch behandelt.
  - Umsetzung: `ParameterKind` um `block` erweitern und `BlockParameter` überall durch die Art ersetzen.
- [x] **M2.6 Globales Flag `_expandingTyped` entfernen.** Während `ExpandTypedCall` werden auch verschachtelte typisierte Aufrufe sofort expandiert.
  - Umsetzung: Den Modus als Parameter durch `ExpandCall` reichen.
- [x] **M2.7 Typisierte Makros ohne doppelte Codeerzeugung.** `CreateTypedMacroValue` und `CreateTypeOfMacro` kompilieren das Argument, nur um seinen Typ zu lesen. Danach wird es in der Expansion noch einmal kompiliert. Das kann IL und Seiteneffekte verdoppeln.
  - Umsetzung: Eine reine Typabfrage (`InferType(node)`), die keinen Code erzeugt.

## Phase M3 – Struktur (P2)

- [x] **M3.1 Eingebaute Makros als Tabelle.** Die `if (name == …)`-Kette in `ExpandCall` durch ein `Dictionary<string, BuiltinMacro>` ersetzen. Jedes eingebaute Makro wird damit testbar und lässt sich einzeln dokumentieren.
- [x] **M3.2 Sonderfälle über Attribute statt über Namen.** `debug_only` und `defer` sind über ihren Namen hart verdrahtet. Ein Nutzermakro mit diesem Namen erbt ihre Semantik.
  - Umsetzung: Ein einziges `BuiltInAttribute(string)` in `Socordia.Runtime/CompilerService`, gesetzt in `System.scs` als `@BuiltIn("defer")` bzw. `@BuiltIn("debug_only")`. Neue Sonderverhalten brauchen nur einen neuen Namen, kein neues Attribut; unbekannte Namen sind ein Fehler.
- [x] **M3.3 `CompileTimeEvaluator` erweitern.** Heute geht nur `#typeof(p) == "X"`.
  - Umsetzung: `!=`, `&&`, `||`, `!`, `else if`-Ketten, mehrere Parameter und Konstanten wie `isDebug`.
  - Typnamen in Socordia-Schreibweise (`i32[]`) statt in .NET-Schreibweise (`Int32[]`). Dafür `len` in `System.scs` anpassen.
- [x] **M3.4 Deklarierte Parametertypen prüfen.** `assert(condition: bool, …)` und `dbg(expr: i32)` suggerieren eine Typprüfung, die nicht stattfindet.
  - Umsetzung: Nach der Expansion prüfen, ob das Argument zum deklarierten Typ passt, oder die Typen in `System.scs` durch `expr` ersetzen. Hängt von M2.7 ab.
- [x] **M3.5 Nur Makros in `MacroLibAttribute` speichern.** Heute landet der ganze Text jeder Datei mit einem Makro im Attribut, also auch normaler Code.
  - Umsetzung: Nur die Quelltextbereiche der `MacroDeclaration`s speichern, zusammen mit der `module`-Zeile.
- [x] **M3.6 Referenzen per `MetadataLoadContext` lesen.** `Assembly.LoadFrom` in `Driver.ReferencedMacroSources` lädt die Assembly in den Compilerprozess und sperrt die Datei.

## Phase M5 – Aufräumen (P3)

- [x] **M5.1 `SyntacticMacros.cs` auflösen.** Die Datei ist auskommentierter LeMP-Altcode, aktiv ist nur `OpMap`. Die noch gewünschten Teile (`+=`, `-=`, `*=`, `**`, `%`, `!!=`, Operatorüberladung) in den Parser oder die Lowering-Stage verschieben, den Rest löschen. Den Verweis in [Phase 11](./ROADMAP.md#phase-11--macros-geplant) anpassen.
- [x] **M5.2 Kommentare und Reihenfolge in `MacroExpander`.** Den verwaisten Kommentar über `ParameterNames` entfernen und die Felder (`_root`, `_deferred`, `_deprecated`, `_expansionCount`) an den Anfang der Klasse stellen.
- [x] **M5.3 `MacroExpander` aufteilen.** Nach M3.1 in `MacroExpander` (Durchlauf), `TemplateInstantiator` (Parsen, Hygiene, Einsetzen) und `BuiltinMacros` (eingebaute Makros) trennen.

---

## Compiler-Roadmap, Phase 0 (aus [ROADMAP.md](./ROADMAP.md))

## Phase 0 – Vorbereitung (erledigt)

- [x] Alle 7 Repos der Organisation geklont (in diesen Ordner)
- [x] Issues des Haupt-Repos gesichtet

## Compiler-Roadmap (aus ROADMAP.md)

### Phase 1 – „Distil“ identifiziert (Basis für Phase 3)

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

### Phase 3 – Distil durch Cilica ersetzen (abgeschlossen, aus ROADMAP.md)

- [x] Abhängigkeit identifiziert (DistIL.Core, direkt und transitiv über LanguageSdk.Templates.Core)
- [x] `Cilica.Core` 0.20.8-preview eingebunden (fest gepinnt). `Cilica.OptimizerTask` nicht genutzt.
- [x] Skill `cilica-optimizer` angewendet
- [x] Alle Paketverweise stehen auf `Cilica.Core`: `SocordiaC`, `Socordia.CodeAnalysis`, `Socordia.Build.Tasks`;
  DistIL ist nirgends mehr referenziert. Entscheidung siehe [ADR 0001](./adr/0001-replace-distil-with-cilica.md).


### Phase 4 – Offene Issues (Socordia-Org/Socordia)

- [x] **Socordia-DU in .NET-11-Union-Form ausgegeben** (`sealed` Struct mit `UnionAttribute`, ein verschachteltes Struct pro Fall mit Feldern). Geprüft durch `CompilerCompatibility.Tests`. Siehe ADR 0001.
- [x] **#183 Is Pattern for ranges:** `is 1..5` und `is 1..<5` funktionieren bereits über die Bereichsmuster. Neu ist das Muster `empty` für Zeichenketten (`if (s is empty)`, auch als `empty =>`-Arm in `match`), das `none` und `""` trifft und bei anderen Typen einen Compilerfehler meldet. Tests in `PatternMatchingTests`.

### Phase 5 – Compiler-Kompatibilitätstests (in Arbeit)

- [x] Testprojekt src/CompilerCompatibility.Tests (net10.0). Startet SocordiaC als Prozess und prüft die erzeugte Assembly.
- [x] Defekt behoben: Die Ausgabe war nicht ladbar. Ursachen: (1) Main war sync void und kehrte vor dem Schreiben zurück, (2) die Assembly hatte einen leeren Namen, (3) DefineDefaults() fehlte, sodass die Optimierungsstufe O0 nicht existierte.
- [x] hello.scs wird kompiliert, lädt und main läuft (beide Tests grün).
- [x] Assembly-Version: Platzhalter 1.0.65535.65535 behoben. Ursache: Version.Parse setzt Build/Revision auf -1, beim Schreiben wird das zu 65535. Jetzt auf vier Komponenten normalisiert (1.0.0.0).

- [x] Testgruppe DU-Form: Struct, UnionAttribute, Feld pro Fall (DiscriminatedUnionTests).
- [x] Jede Kompilation erhält einen eigenen Root-Namespace, damit mehrere Assemblies in einem Prozess laden.
- [x] **Portabler SDK-Verweis:** `SocordiaC` und `Socordia.Sdk.csproj` referenzieren `LanguageSdk.Templates.Core`
  als NuGet-Paket; die Version steht zentral in `src/Directory.Packages.props`. Ein benachbarter Checkout des Forks
  ist dafür nicht mehr nötig.
- [x] **Regressionstests für `out`, globale Variablen und Klassen:** `FeatureTests.OutParameter_WritesCallerVariable`,
  `FeatureTests.GlobalVariable_AppliesInitializer`, `ClassInheritanceTests` und `TypeBodyMemberTests`.
- [x] **Geprüft (2026-12-14):** Zwei Einträge der Liste „known broken" in `FeatureFixtureTests` waren nur veraltete
  Fixtures, keine Lücken: `class-members.scs` schrieb `x: i32;` ohne `let`, `unit.scs` schrieb `unit cm;` ohne
  `of f64;`. Beide sind korrigiert und die Einträge entfernt; die Fixtures übersetzen jetzt. Offen bleiben dort
  `union` und `initializer-list` (jeweils mit dem Fehler des Compilers belegt). `delegate`, `sizeof` und `tuple` sind umgesetzt.

### Bekannte Fehler (Compiler)

- [x] **Globale Variable wird nicht initialisiert (behoben):** Initialisierte Felder bekommen ihren Wert jetzt über einen statischen Konstruktor (`.cctor`) pro `Globals`-Typ. Vorher wurde nur ein Metadaten-Standardwert gesetzt.
- [x] **Enum-Werte beginnen bei 1 (behoben):** Nicht angegebene Werte werden ab 0 vergeben. Ursache: der Index zählte alle Kinder des Enums, nicht nur die Member.

## Phase 1 – „Distil“ identifiziert (aus ROADMAP.md, abgeschlossen)

- [x] Sicherheitswarnungen NU1903 für Microsoft.Build.Tasks.Core und Microsoft.Build.Utilities.Core behoben. Eingebunden ist 18.13.1, dotnet list package --vulnerable meldet für Socordia.Sdk keine verwundbaren Pakete mehr.
- Ziel-Frameworks: src/Directory.Build.props und TestProject1 setzen net11.0.

## Phase 2 – Dependency-Update und Upgrade auf .NET 11 (abgeschlossen)

Alle Projekte der Organisation stehen auf net11.0, alle NuGet-Pakete werden zentral verwaltet,
Legacy-Pakete sind entfernt und Dependabot ist eingerichtet. Vorgehen wie in der Roadmap beschrieben:
Zielframework setzen, Pakete aktualisieren, bauen, testen — alles erledigt.

### 2.1 Hartkodierte Zielframeworks (abgeschlossen)

Alle Projekte stehen auf net11.0:

| Datei | Aktuell | Ziel |
|---|---|---|
| `src/*/*.csproj` (13 Projekte) | net9.0 | net11.0 |
| `VSCode-Extension/LSP/LSP-Server.csproj` | net9.0 | net11.0 |
| `.vscode/launch.json`, `Backlang-Compiler/Properties/launchSettings.json` | Pfade/Args mit `net7.0` | net11.0 |
| `VSCode-Extension/Source/client/src/assets.ts:115` | `"net7.0"` | net11.0 |
| `learn-solution/Solution/Solution.scsproj` | net9.0 | net11.0 |
| `socordia-templates/socordia-templates.csproj` | net9.0 | net11.0 |

Damit ist Phase 2.1 abgeschlossen.

### 2.2 NuGet-Pakete (aus ROADMAP.md, abgeschlossen)

**Zentrales Package-Management** in jedem Repo: `Directory.Packages.props` mit `ManagePackageVersionsCentrally`,
jede Version genau einmal deklariert, die Projekte nennen nur den Paketnamen.

| Repo | Datei | Umfang |
|---|---|---|
| Socordia | `src/Directory.Packages.props` | 12 Pakete inkl. `GitVersion.MsBuild` aus `Directory.Build.props` |
| VSCode-Extension | `Directory.Packages.props` | LSP, LSP.Tests, DebugAdapter und `LSP/Directory.Build.props` |
| LanguageSdk.Templates | `LanguageSdk.Templates.Core/Directory.Packages.props` | nur die Core-Bibliothek |
| socordia-templates | `Directory.Packages.props` | nur das Pack-Projekt |

Die Projekte unter `LanguageSdk.Templates/templates/content` behalten ihre Versionen am Verweis: sie sind
Template-Nutzlast, die in ein neues Repository kopiert wird, wo diese Datei nicht existiert.

- **Legacy-Pakete entfernt:** `System.Resources.ResourceManager 4.3.0` (der Build warnte NU1510, das Paket ist
  ohnehin Teil des Frameworks) und `System.Runtime.Experimental 7.0.0-preview` — beide wurden nicht mehr gebraucht.
- **`LeMP` entfernt:** nirgends im Code benutzt (weder in `SocordiaC` noch in `Socordia.Build.Tasks`; der Parser ist
  Socordias eigener).   Der frühere direkte Verweis war Altlast. `Loyc.Syntax` ist inzwischen ebenfalls entfernt: kein Projekt
    und kein Props-File referenziert es mehr, und der lebende Code benutzt keine Loyc-Typen.
- **Unbestimmte Version gepinnt:** `Microsoft.TemplateEngine.Tasks 7.0.120` in `socordia-templates` und
  `LanguageSdk.Templates`. Eine zentrale Version ist dafür nicht möglich — der Template-SDK markiert das Paket als
  implizit definiert, NuGet lehnt eine `PackageVersion` dafür ab (NU1009).
- **Veraltete Versionen angehoben:** `Microsoft.Build*` 18.13.1, `OmniSharp.*` 0.19.11 (waren schon), Tests:
  `Microsoft.NET.Test.Sdk` 18.13.0, `MSTest.*` 4.5.3, `coverlet.collector` 10.1.1, `xunit` 2.9.3,
  `xunit.runner.visualstudio` 4.0.2.
- **Verwundbar:** `dotnet list package --vulnerable --include-transitive` meldet für `Socordia.sln` und
  `LSP-Server.sln` keine anfälligen Pakete.
- **Dependabot:** `Socordia`, `socordia-templates` und `LanguageSdk.Templates` haben jetzt eine
  `.github/dependabot.yml`. Die vorhandenen in `VSCode-Extension` und `learn` waren wirkungslos
  (`package-ecosystem: ""` ist ungültig) und sind korrigiert: `nuget` unter `/LSP`, `npm` unter `/Source`,
  `github-actions` an der Wurzel.

Offen (beim Update gefunden, braucht eine eigene Änderung):
- **`MrKWatkins.Ast` bleibt auf 0.9.129.** Ab 0.9.140 verlangt `Validator<TContext, TBaseNode>` `Node<TBaseNode>` als
  Constraint; `ModuleDeclarationValidator`, `ImportValidator`, `ClassTypenameValidator`,
  `InterfaceTypenameValidator` und `OperatorDefinitionValidator` erben aber direkt von `AstNode` (CS0311).
- **Eigene Backlang-Pakete:** `Backlang.Codeanalysis/Contracts/Driver 1.0.84` (VSCode-LSP),
  `Backlang.Templates 1.0.9` (NET.Sdk) — ob es neuere Versionen aus dem Socordia-Repo gibt, ist weiter offen.

### Issues (aus ROADMAP.md, per Compiler-Test bestätigt)

- [x] #216 working string interpolation implementation
- [x] #193 If-Statement is implemented
- [x] #194 While-statement is implemented

## Phase 4 – Umgesetzte Sprachkonstrukte (aus [ROADMAP.md](./ROADMAP.md))

Die abgehakten Punkte der Roadmap stehen ab hier; die Roadmap führt nur noch die offenen.

- [x] #182 Define multiple variables with one single line (Feature)
  - Alle drei Formen laufen: `let (x, y) = p;` über `Deconstruct`, `let (x, y) = (1, 2);` über ein Tupel-Literal und
    `let (x, y) = 42;` kopiert denselben Wert in alle Namen (`DeconstructionTests`, 10 Tests inklusive Fehlerfälle).
  - Issue am 2026-12-15 geschlossen.
- [x] #195 for loop is implemented
  - `for x in a..b` und `for x in a..b { … }` laufen über eine Range; `break`, `continue`, Sprungmarken, verschachtelte
    Schleifen, typisierte Laufvariable und ein Rumpf ohne Klammern sind abgedeckt (`ForLoopTests`, 14 Fälle). Details
    unter [`for`-Schleife über eine Range](#for-schleife-über-eine-range-195-aus-roadmapmd).
- [x] #196 extension methods are implemented
  - Eine Erweiterung ist ein `implement`-Block. Auf einem Typ derselben Assembly werden die Mitglieder zu Methoden des
    Typs, und ein Aufruf über eine Instanz erreicht sie (`InstanceMethodTests`).
  - **Korrektur:** Auf einem Typ einer anderen Assembly (`implement System.String { … }`) übersetzte der Block zwar,
    schrieb die Methode aber nicht in die Ausgabe; der Aufruf scheiterte zur Laufzeit mit `MissingMethodException`.
    Erst jetzt erzeugt der Compiler dafür echte Extension-Methoden, siehe
    [Extension-Methoden auf Fremdtypen](#extension-methoden-auf-fremdtypen-aus-bootstrap-plan-g6-und-g15).
- [x] #197 unit of measure types are implemented
  - Eine Unit wird als eigener Typ mit einem Rohwertfeld `value__` ausgegeben (`FeatureTests.UnitOffset_WithNumber_KeepsUnit`
    liest den Wert über dieses Feld), und die Regeln rechnen zwischen Units um (`MixedUnitAddition_ConvertsWithRule`,
    `TransitiveConversion_ChainsRulesThroughMiddleUnit`).
- [x] #198 classes, structs, unions are implemented
  - Klassen und Structs laufen (Felder, Constructoren, Methoden, Wertkopie: `StructValueTypeTests`, `FieldAccessTests`).
  - `union Name(T1, T2);` parst und wird ausgegeben (siehe
    [`Union of existing types`](#union-of-existing-types-201-aus-roadmapmd)); die Memory-Union-Form `union Name { … }`
    mit überlappenden Feldern (`FieldOffset`) ist ebenfalls umgesetzt (`MemoryUnionTests`).
  - Issue am 2026-12-15 geschlossen. Die offenen Teile (`match` über DUs, Abgleich mit C#-Union-Metadaten) stehen
    weiter in der [ROADMAP.md](./ROADMAP.md).
- [x] #199 free functions are implemented
  - Eine freie Funktion steht als statische Methode im `Globals`-Typ ihrer Kompilation; Details unter
    [Freie Funktionen](#freie-funktionen-199-aus-roadmapmd).
- [x] #200 global variables are implemented
  - Eine globale Variable steht wie eine freie Funktion im `Globals`-Typ; ein Initialisierer landet in einem
    generierten statischen Constructor (`FeatureTests.GlobalVariable_AppliesInitializer`,
    `GeneratedStaticConstructor_IsCompilerGenerated`).
- [x] #202 vs code extension is ported to new ast (betrifft VSCode-Extension)
  - Der Sprachserver arbeitet auf `Socordia.CodeAnalysis.AST` (Projektverweis), Loyc- oder Backlang-Reste gibt es
    nicht mehr; Dokumentfilter und Dateiendungen sind `.scs` und `.scsproj`, der registrierte Debugger heißt
    `socordia`. Der Debug-Adapter hängt an keiner AST.
  - Beim Abhaken gefunden und behoben: Die Vorlage für `tasks.json`/`launch.json` suchte `*.scproj` und fand damit
    nie eine Projektdatei - es wurde also nichts erzeugt -, und sie nannte als Debugger-Typ `dotnetdbg` statt
    `socordia`.
- [x] #203 Ranges are implemented
  - Inklusiv und exklusiv: `for x in a..b` schließt die obere Grenze ein, `for x in a..<b` stoppt davor
    (`UpperBound_IsIncluded`, `UpperBound_IsExcluded`).
  - Die Richtung folgt der Reihenfolge der Grenzen, für beide Formen: `4..1` zählt herunter, `3..<1` ergibt `3, 2`
    (`ExclusiveRange_CountsDownToTheBound`). Gleiche Grenzen laufen mit `..` einmal und mit `..<` nie
    (`EqualBounds_RunOnce`, `ExclusiveRange_WithEqualBounds_IsEmpty`), und eine berechnete Grenze wird einmal gelesen
    (`Bound_IsEvaluatedOnce`, `ExclusiveBound_IsEvaluatedOnce`).
  - Ein eigenes Token `..<` (`TokenType.RangeUntilOperator`) macht die Grenze eindeutig; der Lexer bevorzugt das
    längere Lexem, damit `..<` nie als `..` plus `<` gelesen wird.
  - Eine Range ist ein **Wert**: `let values = 1..4;` materialisiert ein unveränderliches `i32[]` mit `1, 2, 3, 4`; `1..<4` gibt drei
    Elemente, `4..1` zählt abwärts, `2..<2` ist leer (`Range_IsAnArrayOfTheValues`,
    `RangeValue_KeepsTheDirectionOfTheBounds`). `Length` und `values[i]` funktionieren wie an jedem Array.
  - `CreateRangeArray` (`Utils.Values.cs`) liest beide Grenzen einmal in Slots, wählt die Richtung in zwei Blöcken
    (Schritt `1` oder `-1`, Länge aus dem Abstand plus eins bei `..`) und füllt das Array in einer Zählerschleife.
  - Eine `for`-Schleife über eine *geschriebene* Range materialisiert nichts: `ForStatementListener` senkt sie auf
    denselben Zähler ab und unterscheidet nur den Vergleich (`<=` gegen `<`, jeweils auf `x * step`). `for x in
    1..1000000` legt damit kein Array an.
  - Bewusst abweichend vom Issue: `Enumerable.Range` wird nicht benutzt. Der Compiler erzeugt IL direkt und soll keine
    LINQ-Abhängigkeit in die Ausgabe ziehen; Zählerschleife und Array-Füllung leisten dasselbe ohne Referenz. Die
    fehlerhafte Notiz in `learn/the-basics/data-1/ranges.md` (Range als Array) ist jetzt korrekt beschrieben.
- [x] #204 member functions are implemented
  - Ein Mitglied steht in einem `implement`-Block; Aufruf, Feldzugriff und Zuweisung funktionieren
    (`InstanceMethodTests`, `FieldAccessTests`, `OverrideTests`).
  - Offen: Ein `func` **im Klassenrumpf** wird geparst, aber nicht an den Typ gehängt (`No matching member 'Get' on
    'Pipe'`), und ein `prop` im Klassenrumpf bricht mit „No value for property with key Modifiers" ab — beides steht
    als bekannter Fehler in der [ROADMAP.md](./ROADMAP.md).
- [x] #205 interfaces are implemented
  - Eine Schnittstelle wird als abstrakte virtuelle Signatur ausgegeben, ein Typ wird auf ihr Mitglied gemappt, und ein
    Aufruf über die Schnittstelle erreicht die Methode des Typs (`InterfaceTests`, sieben Fälle bis hin zu `as` und
    einer Schnittstelle der Laufzeit).
- [x] #206 Ctor and dtor are implemented
  - `constructor`, `destructor` und `finalizer` werden geparst und als `.ctor`, `<dtor>` und `Finalize`-Override emittiert. Der Destruktor ist als compiler-generiert markiert und trägt einen Namen, der kein gültiger C#- oder Socordia-Bezeichner ist; nur die vom Compiler erzeugte Scope-Bereinigung ruft ihn auf (Tests `Constructor_IsEmittedAsCtor`, `Destructor_IsCompilerGeneratedAndHiddenFromCSharp`, `Finalizer_OverridesFinalize`).
  - `Type::new(...)` erzeugt eine Instanz über den passenden `.ctor`, und `Type::Member(...)` ruft ein statisches Member auf (Tests `New_CreatesAnInstance`, `StaticMember_IsCalledOnTheType`).
  - Felder zuweisen geht inzwischen: `implement Point { constructor(x: i32) { X = x; } }` schreibt das Feld des
    Empfängers (`instance-methods.scs`, `FieldAccessTests`). Die frühere Notiz, das gehe noch nicht, war veraltet.
- [x] #207 Make primary ctor working
  - Syntax wie in C#: `class Person(name: string, age: i32)`, auch an einem `struct`. Erzeugt werden die Property je
    Parameter (privat befüllt, `mut` macht sie schreibbar) und der passende `.ctor`; Details und Grenzen stehen unter
    [Primary Constructor](#primary-constructor-207-aus-roadmapmd).
- [x] #208 generate a copy ctor like C# records does
  - `Copy` in `Socordia.Base.Mixins` erzeugt das Paar eines C#-Records: `constructor(original: SELF)` liest die Felder
    des Originals, `Copy() -> SELF` ruft `SELF::new(self)`. Ein handgeschriebener Constructor des Typs bleibt damit
    unberührt, und der Feld-Constructor `Type::new(…)` verschwindet nicht: nur ein *geschriebener* Constructor
    verdrängt ihn (`CopyMixinTests`).
  - Offen: nur `for class`. Ein Struct mit zwei Constructoren löst `Type::new(…)` noch nicht auf.
- [x] #209 operator overloading is implemented
  - `operator func <name>` in `implement <Typ>` wird als statische `op_*`-Methode mit `SpecialName` emittiert (`OperatorNames`, Test `Operator_IsEmittedUnderItsCilName`), und der Lookup `TryGetOperator` übergibt die Operanden. Ein unbekannter Name bleibt eine gewöhnliche statische Methode (`UnknownOperatorName_StaysAPlainStaticMethod`).
  - Aus dem Quelltext aufrufbar: wie in C# stehen beide Operanden in der Deklaration (`operator func add(lhs: Box, rhs: Box)`), und `a + b` ruft `op_Addition` auf (`Addition_CallsTheOperatorOfTheDeclaringType`); `==` und `!=` sind zwei Deklarationen (`Equality_CallsTheOperatorOfTheDeclaringType`).
  - Eine frühere Notiz behauptete hier, `a + b` sei end-to-end geprüft; das war falsch und ist korrigiert. Zwei Fehler dabei behoben: eine Deklaration mit falscher Stelligkeit ließ den Compiler mit „Index was outside the bounds of the array" abstürzen (jetzt `No operator '+' for 'Box' and 'Box'`, `OperatorWithTheWrongNumberOfOperands_IsReported`), und ein Ausdruck ohne passenden Operator landete als ungültiges `BinaryInst` in der IR-Prüfung.
- [x] #210 generate Deconstruct for classes/structs
  - Als Mixin `Deconstruct` in `Socordia.Base.Mixins`: `includes Deconstruct` erzeugt `func Deconstruct(out __X: i32, …)`
    mit einem `out`-Parameter je Feld, gefüllt aus den Feldern der Instanz. Die Namen tragen `__`, damit die erzeugten
    Parameternamen nicht mit den Feldern kollidieren.
  - Umgesetzt ist auch die Zerlegungssyntax `let (x, y) = p;`: sie ruft `Deconstruct` des Typs auf, ein Name je
    out-Parameter, in Deklarationsreihenfolge (`DeconstructionTests`). Zu viele Namen, ein unveränderlicher Name oder
    ein Typ ohne den Mixin werden gemeldet.
  - Offen: keine automatische Erzeugung ohne `includes`. Details zu Mixin und `out`-Argumenten unter
    [`Deconstruct` als Mixin (#210) und `out`-Argumente (#222)](#deconstruct-als-mixin-210-und-out-argumente-222).
- [x] #214 All nodes have their source location saved
  - Jeder Knoten trägt seine Stelle im Text: `ParsePrimary` und `TypeNameParser` nehmen die Token vom ersten bis zum
    letzten gelesenen, ein Identifier sein eigenes Token, eine Signatur ihren Namen bis zur schließenden Klammer, ein
    Block seine geschweiften Klammern; zusammengesetzte Knoten ohne eigenen Text erben die Stelle ihres Konstrukts.
  - Nachweis: `SourceLocationTests` prüft Deklarationen, Anweisungen, Parameter und Ausdrücke (Aufruf, Memberzugriff,
    Cast, Array, Zerlegung) — je Knoten ein Span, keine Parsefehler (`EveryNodeKnowsWhereItStands`,
    `EveryNodeOfAnExpressionKnowsWhereItStands`).
  - Ausgenommen bleiben die Platzhalter `EmptyNode` und `NoTypeName`, die für nichts im Text stehen.
- [x] #215 Compiler debugging options
  - `scc build --print-ast --print-ir` zeigt zuerst die geparsten Bäume vor den Umschreibungen, danach die IR der
    Methoden. Beide Schalter funktionieren einzeln und unterdrücken die Dateiausgabe. `--emit-ir` bleibt erhalten.
  - Nachweis: `CheckCommandTests` prüft die Reihenfolge mehrerer Dateien, die IR beider Schreibweisen sowie die
    Trennung von JSON-Diagnosen und Debug-Ausgaben bei einem Typfehler.
- [x] #217 add metrices
  - `CompilationMetrics` misst die abgeschlossenen Phasen und die gesamte Pipeline pro Übersetzung. Nur
    `--is-debug` aktiviert die Messung und die Ausgabe auf stderr, nicht `--debug-symbols` allein.
  - Nachweis: `CheckCommandTests.Metrics_RequireDebugMode_NotJustDebugSymbols`. Die Zeiten sind Wandzeiten
    zwischen den Phasengrenzen, keine CPU-Zeiten einzelner Methoden.
- [x] #218 working unit of measure types
  - Die Einheiten veröffentlichen ihr `ParseSymbol`. Der Modul-Initializer registriert die Symbole vor den
    eigenen Initialisierern, auch für Präfixe und erst in Funktionskörpern gebildete Produkte.
  - `Measurement::Parse("11 kg")` liefert Wert und Symbol. Die Zahl ist kulturunabhängig, der Abstand optional.
    Unbekannte und mehrdeutige Symbole sind Fehler. Die Funktion rechnet Einheiten nicht um.
  - Belege: Fixture `unit-measurement-parse` mit `11<kg>`, `MeasurementTests` für Typen, Referenzen und Konflikte
    sowie `SdkImplicitReferenceTests` für das Kilogramm aus der Basisbibliothek.
- [x] #220 implement decimal type use (Feature)
  - `decimal` ist ein primitiver Typname wie `i32`: ohne Namespace geschrieben, als Rückgabetyp, Parameter, Feld und in
    `let price: decimal = 1.5m;` (`Decimal_IsAPrimitiveType`). Aufgelöst wird er auf `System.Decimal` — einen
    `PrimType` gibt es dafür nicht, weil der Backend ihn nicht kennt (`Utils.RuntimePrimities`).
  - Ein Literal schreibt der Suffix `m`: `1.5m`, `42m`. Der Parser liest die Ziffern mit der invarianten Kultur, damit
    der Wert nicht von der Sprache der Maschine abhängt (`DecimalLiteral_KeepsTheWrittenDigits`), und der Emitter baut
    ihn aus Mantisse und Skala: `new Decimal(mantisse)` geteilt durch die passende Zehnerpotenz über `op_Division`
    (`Decimal_AddsExactly`).
  - Rechnen läuft über die Operatoren von `System.Decimal`; ein Wechsel von `decimal` in einen anderen Typ ist nicht
    implizit und bleibt ein Fehler.
  - **Nebenbei behoben:** Jeder Literal-Suffix war kaputt: `1024us`, `1024l` und `1.5f` endeten in „The method or operation is not implemented“.
    Ursache war ein zweiter `LiteralNode` um den Zahlknoten. Der Suffix benennt jetzt die Zahl, prüft ihren Wertebereich
    (`300ub` meldet „does not fit 'Byte'“) und `f` erzeugt eine `f32`-Konstante (`SuffixedLiterals_HaveTheirNamedType`,
    `SuffixedLiteral_OutOfRange_IsReported`).
  - Editor: `decimal` steht in der Grammatik und in der Typenliste des Sprachservers, und die Zahlen-Regel erkennt
    Fließkommazahlen und Suffixe (`1.5f`, `1.5m`, `1024us`).
  - Offen: kein impliziter Wechsel zwischen `decimal` und den Zahlen des Backends, und kein `decimal`-Cast.
- [x] #222 Add out parameter to functions
  - `out`-Parameter gehen jetzt auch an einem Mitglied und an einer Schnittstelle als Zeiger (`T&`) mit
    `ParameterAttributes.Out`; vorher tat das nur eine freie Funktion.
  - Ein Aufrufer kann sie füllen: die Kandidatensuche vergleicht den Wert mit dem Typ hinter dem Zeiger, und
    `Utils.ConvertArguments` gibt dem Aufruf die Adresse der Variablen statt ihres Werts
    (`ConvertParameter`). Vorher war ein `out`-Aufruf aus Socordia-Quelltext unmöglich
    („No matching overload").
  - Offen: Ein Ausdruck, der keine Variable ist, kann nicht als `out`-Argument dienen; das meldet die IR-Prüfung.
- [x] #223 Add params parameter
  - Syntax: `func hello(x: i32, ...values: f32) {}` — der Name ist Pflicht, weil der Rumpf das Array lesen können
    muss; die Form `...f32` aus dem alten Plan wird ebenfalls gelesen und lässt den Parameter unbenannt. Ein Aufruf
    `hello(1, 2.0f, 3.0f)` sammelt die überzähligen Argumente in einem `f32[]`.
  - Der Parameter wird als `T[]` deklariert und trägt `System.ParamArrayAttribute` — die Laufzeitkonvention, damit
    ein Aufruf den Parameter erkennt. Die geplante eigene Liste `ParamsFunctions` entfällt damit. Aufrufe aus einer
    anderen Kompilation finden den Parameter noch nicht: dort meldet ein importiertes `MethodDesc` seine `ParamDef`s
    nicht.
  - Details und die offene Grenze (Array-Literale) stehen unter [Params-Parameter](#params-parameter-223-aus-roadmapmd).

## Unit-of-Measure-Konvertierungsregeln (Phase 6)

- `rules for` mit `to`/`from` erzeugt `CompilerGenerated`-Methoden `ConvertTo<Ziel>`
  (`ConversionRule_CreatesGeneratedConvertMethod`, `ConversionRule_ConvertsToTargetUnit`).
- Gemischte Addition nutzt die Regel, auch über Zwischen-Units. Ohne Regel werden Addition und Zuweisung
  abgelehnt (`MixedUnitAddition_ConvertsWithRule`, `TransitiveConversion_ChainsRulesThroughMiddleUnit`,
  `MixedUnitAddition_WithoutRule_IsCompilerError`, `UnitAssignment_Mismatch_ReportsTypeMismatch`).
- Addition und Subtraktion gleicher Units, Skalierung mit einer Zahl, Unit-Casts (`as unit`), Offsets und
  Grenzen sind umgesetzt (`SameUnitAddition_AddsRawValues`, `UnitScalarMultiplication_ScalesRawValue`,
  `CastExpression_ConvertsToNamedUnit`, `UnitOffset_WithNumber_KeepsUnit`, `UnitBounds_AreReported`).
- `unit cm` funktioniert als Parametertyp. Gruppen können als Typ verwendet und auf ihre Basiseinheit
  umgerechnet werden (`UnitGroup_ConvertsToBaseUnit`). Regeln über eine Bibliotheksgrenze sind durch
  `ConversionRuleFromReferencedLibrary_IsUsedByConsumer` und `MassAndTimeRules_FromReferencedLibrary_AreUsedByConsumer` belegt.
- Literale und Typnamen für zusammengesetzte Units wie `km/h` sind vorhanden. Die Multiplikation erzeugt den
  passenden Typ (`MultiplyingTwoUnits_ComposesTheResultType`, `BaseSquare_FromAProduct_IsTheDeclaredSquare`).
  Die [Roadmap](./ROADMAP.md#phase-6--unit-of-measure-konvertierungsregeln-offen) führt die noch offenen Fälle.

## Standardmakros und Zerlegung (Phase 11)

- `Socordia.Base/Macros/System.scs` enthält `#assert`, `#unless`, `#repeat`, `#timeit`, `#debug_only`, `#with_lock`
  und `#defer`. `MacroCallTests` prüft die Expansion; `#defer` und `#use(name = expr) { ... }` nutzen beide
  `try`/`finally`. Der Codegen-Fall `return` innerhalb von `try` ist inzwischen behoben (siehe „Exceptions: `throw` mit jedem Typ, `catch` und `finally`“).
- `#enum_to_string`, `#static_assert`, `#deprecated`, `#memoize` und `#nameof` werden vom `MacroExpander`
  behandelt. Belege: `MacroCallTests` (Expansion bzw. Diagnose) und `MemoizeTests` (Laufzeitverhalten).
- `let (a, b) = tuple;` ist Deklarationssyntax, kein Makro (`DeconstructionTests.Deconstruction_OfATupleLiteral_GivesEachNameItsElement`).
- `#guard` (Block bei wahrer Bedingung), `#swap` (`i32`), `#todo` (Nachricht als Ausdruck) und `#dbg`
  (`i32` unverändert zurückgeben) sind vorhanden; die geplanten Erweiterungen bleiben in der Roadmap.
- Eine Block-Parameterart `lambda` setzt den Block als parameterloses Lambda (`() => { … }`) ein, statt ihn als
  Text zu inlinen. `return` verlässt damit nur das Lambda, der Block läuft erst beim Aufruf, und jeder Aufruf
  erzeugt frische Bindungen. Belege: `MacroCallTests` (Expansion) und `BlockMacroLambdaTests` (Laufzeit).

## Weitere .NET-Sprachkonstrukte (Phase 12)

- `get`/`set`-Properties und Indexer (`func this(...)`) funktionieren beim Lesen und Schreiben
  (`PropertyTests`, `IndexerTests`). `init` und Property-Metadaten bleiben offen.
- Konstruktoren, Destruktoren und Finalizer sind durch `ConstructorDestructorTests` belegt. Primärkonstruktoren
  und `implement`-Blöcke sind unter [Phase 4](#phase-4--umgesetzte-sprachkonstrukte-aus-roadmapmd) dokumentiert.
- Die bestehende Operatorüberladung emittiert und verwendet `op_*`-Methoden (`OperatorOverloadingTests`).
  Range-Werte und Range-Schleifen sind unter #203 dokumentiert; ein Bereichszugriff auf Sequenzen ist davon getrennt.
- `Utils.EmitAttribute` schreibt unterstützte Literalargumente in die Assembly-Metadaten. Die MSTest-Discovery
  liest Attributeen aus der Socordia-Assembly (`MSTestIntegrationTests`); nichtliterale konstante Argumente bleiben offen.

## Mixins – Phase 13 (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Schritt 1 – Syntax und AST**
  - `TokenType`: `[Keyword("mixin")] Mixin`, `[Keyword("includes")] Includes`.
  - `AST/Declarations/MixinDeclaration.cs` (Signatur, Parameter, `for`-Liste, `requires`-Liste, Mitglieder) und `AST/Expressions/MixinReference.cs` (Name + Argumente).
  - `ParsePoints/Declarations/MixinDeclarationParser.cs`; `includes`-Klausel in `ClassDeclarationParser` und `StructDeclarationParser`.
  - Rollout: zunächst `class` und `struct`; `union`, `enum`, `interface` und `implement … includes …` folgen in Schritt 2, sobald der Expander steht. Der Parser soll die Klausel deshalb von Anfang an für alle Typdeklarationen lesen und nur die Anwendung begrenzen.
  - Abnahme: `CompilerCompatibility.Tests` parst ein Fixture mit `mixin`-Deklaration, `includes A, B(arg: true)` und `implement T includes A`, ohne Parserfehler.

- [x] **Schritt 2 – Expansion**
  - `Mixins/MixinExpander.cs` (Sammeln, Auflösen, Argumente binden, `SELF` ersetzen, neu parsen) und `Stages/MixinExpansionStage.cs`, in `Driver.cs` **vor** `MacroExpansionStage` registriert – so können die generierten Mitglieder selbst Makros nutzen.
  - `implement SELF { … }` wird zu `implement <Ziel> { … }`, `implements`-Namen werden an die Schnittstellenliste des Ziels gehängt, Attributeen an das Ziel.
  - Nach der Expansion sind die erzeugten Mitglieder gewöhnliche Deklarationen; `ValidationStage`, `CollectTypesStage`, `ImplementInterfacesStage` und der Emitter bleiben unverändert.
  - Reihenfolge: Mixins werden in Deklarationsreihenfolge angewandt, verschachtelte `includes` zuerst, Zyklen sind ein Fehler.
  - Konflikte: ein selbst deklariertes Mitglied gewinnt gegen ein generiertes; zwei Mixins mit derselben Signatur sind ein Fehler.
  - Abnahme: `class Point includes Equality` enthält nach der Expansion einen `implement Point`-Block mit den Mitgliedern; `MixinTests` prüft Mitglieder, Schnittstellen, Attributeen, Felder, Argumente und die beiden Fehlerfälle. Die Prüfung in den Metadaten der Ausgabe folgt, sobald Klassen Ausgabe erzeugen (siehe „Bekannte Fehler“).
  - Offen aus diesem Schritt: nichts mehr. Das Entfernen der Mixin-Deklarationen aus dem Baum beim Editor (`MixinExpander.Expand(unit, keepDeclarations: true)`) ist umgesetzt, ebenso der `$`-Platzhalter in Namens- und Typposition und `implement … includes …` (siehe unten).

- [x] **Schritt 3 – Diagnosen und `requires`**
  - Unbekanntes Mixin, falsche Typart (`for`), nicht erfülltes `requires` (Schnittstelle fehlt oder Mitglied fehlt), Konflikt zwischen zwei Mixins, Zyklus, falscher Argument-Kind.
  - `requires`-Prüfung erst nach `CollectTypesStage` (neue `ValidateMixinsStage`), weil sie Typwissen braucht; die syntaktische Expansion bleibt davor.
  - Meldungen wie in `learn/mixins.md` dokumentiert.

- [x] **Schritt 4 – LSP**
  - `TextDocumentSyncHandler.ParseDocument` um `MixinExpander` erweitern, damit Hover, Completion und Definition generierte Mitglieder sehen (analog zur Makro-Expansion).
  - Nach `includes` nur Mixins vorschlagen, die laut `for` zur Typart passen.
  - Generierte Mitglieder tragen im `Tag` die Mixin-Deklaration, und der Expander löscht ihre Spans: die Positionen zeigen sonst in den Mixin-Quelltext und damit an eine falsche Stelle im Dokument.
  - Hover auf einem generierten Mitglied zeigt die Signatur und `From mixin 'Name'` – für ein Mixin im eigenen Projekt und für eines aus einer referenzierten Bibliothek. `DefinitionHandler` springt für ein Mixin im eigenen Projekt zur Deklaration und für eines aus einer Bibliothek in ein schreibgeschütztes virtuelles Dokument mit dem gespeicherten Mixin-Quelltext (siehe unten).
  - Der Editor liest die Mixins einer referenzierten Bibliothek aus den Templates ihrer Mixin-Typen (`Describe()`) – vorher wurde nur im `MacroLibAttribute` nach Mixins gesucht, sodass jedes `includes Equality` als `Mixin 'Equality' is not known.` gemeldet wurde, obwohl der Compiler es annahm.

- [x] **Schritt 5 – Standardmixins**
  - `Socordia.Base/Mixins` enthält `Equality.scs`, `EqualityBy.scs`, `Hashing.scs`, `Comparable.scs`, `Ordering.scs`, `Tolerance.scs`, `Arithmetic.scs`, `Aggregates.scs`, `Ranging.scs`, `Increment.scs`, `Identified.scs`, `Versioned.scs`, `Copy.scs`, `Disposable.scs`, `ToString.scs`, `Serialize.scs`, `Deserialize.scs`, `DebugPrint.scs`, `Builder.scs` und `Packable.scs`. Alle sind über `$fields` feldunabhängig; `StandardMixinTests` kompiliert die Mixin-Quellen mit einem Fixture und ruft die erzeugten Mitglieder auf (Werte, Operatorverhalten, Feldkopie).
  - `Builder` erzeugt eine verschachtelte Klasse `Builder` im Zieltyp (`Person.Builder`). Sie hat für jedes Feld eine fließende Setter-Methode `With<Field>(value: <Typ>) -> Builder`, die das Feld in der Builder-Instanz setzt und dieselbe Builder-Instanz zurückgibt, und `Build() -> SELF`, das über den Konstruktor des Zieltyps ein neues Ziel mit den gesetzten Werten erzeugt. Das Ziel selbst bleibt unverändert. Verkettung: `Person.Builder::new().WithName("Ada").WithAge(36).Build()`. `BuilderMixinTests` prüft Setter, Rückgabe und Verkettung im Quelltext (Fixture `Fixtures/Mixins/builder.scs`).
  - `Disposable` deklariert `implements System.IDisposable;` im Mixin-Rumpf und erzeugt ein `Dispose`, das `$fields { $field.Dispose(); }` auf jedes Feld weiterleitet. Der Mixin-Expander hängt die Schnittstelle an den Zieltyp, `ImplementInterfacesStage.ImplementMembers` markiert das erzeugte `Dispose` als `virtual final newslot`, und die Runtime mappt es auf `IDisposable.Dispose`. `DisposableMixinTests` prüft Interface, Mapping und dass der Aufruf wirklich beim Feld ankommt (dessen `Dispose` wirft).
  - `$fields { … }` ist Teil des Expanders (`RepeatPerField`, `MatchingBrace`, `FieldsOf`) und in `learn/mixins.md` dokumentiert; `PlaceholderStatementParser` hält `$name`, `$name.Mitglied` und `$name(...)` als Anweisung parsebar.
  - `$fields(", ") { … }` setzt zwischen die Wiederholungen ein Trennzeichen, sodass daraus eine Liste für einen Aufruf oder ein Array wird; `Copy` baut damit `SELF::new(X, Y, …)`. Der Parser überspringt den Block roh (`Parser.SkipPlaceholderArguments`), weil sein Inhalt keine Anweisung des Dokuments ist.
  - `PlannedFields` sammelt die Felder aller Mixins der Klausel vor der Expansion, damit ein Rumpf mit `$fields` auch die Felder sieht, die ein anderer Mixin erst hinzufügt – die Reihenfolge in `includes` spielt damit keine Rolle.
  - Ein Mixin kann Properties einführen: `prop IsZero: bool { get { … } }` im `implement SELF`-Block wird zu `get_IsZero` am Ziel, und `Aggregates` nutzt das für `IsZero`. Der Expander behandelt die Property wie jedes andere Mitglied (`KeyOf`/`Describe` kennen sie), der Emitter legt die Accessoren an, und `instance.Prop` sowie `instance.Prop = value` laufen über Getter und Setter.
  - Drei Kurzformen gehören dazu: `prop X: T => ausdruck;` (nur Getter, Rumpf ist der Ausdruck; `->` wird ebenso akzeptiert), `prop X: T { get; set; }` (Auto-Property) und gemischte Accessoren wie `{ get { … } set; }`. Ein Accessor ohne Rumpf bekommt ein privates Feld `<X>k__BackingField`, das der Collector anlegt und in dessen Rumpf er liest bzw. schreibt – die Property wird damit wie eine von Hand geschriebene übersetzt.
  - `ToString` deklariert `override func ToString() -> string` und baut den Text aus dem Typnamen und den Feldern: `"SELF(" + $fields(' + ", " + ') { $field } + ")"`. Als `override` ersetzt es `System.Object.ToString`, sodass auch der Aufruf über `object` ankommt (`ToStringMixinTests`).
  - `Packable` erzeugt `Pack() -> u8[]` und `Unpack(data: u8[])`. Beide laufen über `$fields`: `Pack` schreibt jedes Feld mit einem `System.IO.BinaryWriter` über einen `System.IO.MemoryStream` und gibt die Bytes zurück, `Unpack` liest sie mit einem `System.IO.BinaryReader` zurück in die Felder. Welcher Code zu einem Feld gehört, deklariert der Mixin selbst mit `$rule(side, Typ) { … }`; `$code(side, $field)` wird durch den Regelkörper ersetzt, der zum deklarierten Feldtyp passt (exakter Name, dann `*[]`, dann `*`). Der Expander wählt nur aus und kennt weder `BinaryReader` noch `BinaryWriter`: ein Typ, den der Writer selbst schreibt, geht direkt durch, jeder andere wird über sein eigenes `Pack`/`Unpack` gepackt und bekommt die Anzahl seiner Bytes vorangestellt, und ein Array schreibt zuerst seine Elementanzahl und dann jedes Element. `PackableMixinTests` prüft das Byte-Layout, den Rundlauf für Klasse und Struct sowie für ein verschachteltes und ein Array-Feld.
  - `DebugPrint` schreibt Typname und Felder wie ein Debugger: `Point { X = 1, Y = 2 }`, verschachtelt `Box { Size = Size { W = 3, H = 4 }, Label = x }`. Anders als `Serialize` ist der Text nicht zum Zurücklesen gedacht, deshalb nimmt er eine Fließkommazahl mit (deren Text von der Kultur abhängt) und druckt ein Feld eines eigenen Typs über dessen eigenes `DebugPrint`. Der Text eines Feldes ist ein Ausdruck, deshalb ist ein Array-Feld nicht abgedeckt; ein Feldtyp ohne `DebugPrint` wird gemeldet (`StandardMixinTests.DebugPrint_ShowsTheTypeAndItsFields`).
  - `Deserialize` liest den Text von `Serialize` zurück: `Deserialize(text: string)` überspringt den Typnamen und die Klammern, läuft die Felder in Deklarationsreihenfolge ab und wandelt jeden Wert über die Regel seines Typs (`$code(read, $field)`). Beide Mixins müssen gemeinsam eingebunden werden, weil die Reihenfolge der Felder die Reihenfolge der Werte ist. Ein Wert endet am nächsten `, `, ein String-Feld darf deshalb weder `, ` noch `)` enthalten. Fließkommazahlen sind ausgelassen, weil ihre Textform von der Kultur der Maschine abhängt (`1,5` im Deutschen); für sie bleibt `Packable`. `StandardMixinTests.Deserialize_ReadsTheTextBack` prüft den Rundlauf für Klasse und Struct.
  - `Serialize` erzeugt `Serialize() -> string` und schreibt Typname und Felder mit ihren Namen: `Point(X=1, Y=2)`, also mehr als `ToString`, das nur die Werte schreibt. Offen bleibt der Parameter `ignore_fields: bool`, der statt der Felder die Properties nehmen soll — dafür fehlt ein `$properties`-Platzhalter im Expander (`StandardMixinTests.Serialize_WritesTheFieldNames`).
  - Nicht möglich, solange die Sprache sie nicht hergibt (siehe „Bekannte Fehler“ in der [ROADMAP.md](./ROADMAP.md), in `learn/mixins.md` tabelliert): die generischen BCL-Schnittstellen `IEquatable<T>` und `IComparable<T>` (Generics). `System.IComparable` ist möglich, weil `as` von `obj` jetzt entpackt. `ToString` ist nicht mehr blockiert, weil Text jetzt zur Verfügung steht.
  - `System.HashCode` ist als Bauplatz für `GetHashCode` vorgesehen, aber `HashCode::Add<T>` und `HashCode::Combine` sind generisch und damit nicht aufrufbar; `Hashing` mischt die Felder deshalb selbst (`17`, `* 31`, `+`).
  - `Hashing` deklariert `GetHashCode` als `override`, sodass die Methode `System.Object.GetHashCode` ersetzt und eine Hashtabelle sie aufruft (`StandardMixinTests.GetHashCode_OverridesTheRuntimeMember`). Der ungenutzte Bauplatz `CommonIR.GenerateGetHashCode` ist damit entfernt.
  - Transport für Bibliotheken: Das Mixin-Template reist in `Describe()` seines Mixin-Typs und enthält den ursprünglichen Quelltext in `Source`; das `MacroLibAttribute` bleibt den Makros. `MixinExpansionStage` liest die Templates referenzierter Bibliotheken über `ReferencedMacroSources` und die Template-Metadaten. `DefaultImportTests.BaseMixin_IsUsableThroughTheReference` prüft, dass ein Programm die Mixins der Basisbibliothek nutzt, ohne deren Quellen erneut zu übersetzen. Ein `import` ist dafür nicht nötig: `Socordia.Base.Mixins` steht wie `Socordia.Base`, `Socordia.Base.Units` und `Socordia.Base.Macros` in `DriverSettings.DefaultImports`, und die Auflösung eines Mixins läuft ohnehin über den einfachen Namen aus allen gesammelten Deklarationen. Ohne Referenz auf die Bibliothek meldet `includes Equality` weiterhin „Mixin 'Equality' is not known.“
  - Definition für generierte Mitglieder aus referenzierten Bibliotheken: `MixinTemplate.Source` hält die ursprüngliche Mixin-Deklaration, `MixinTemplateWriter` schreibt sie in `Describe()`, der `MixinTemplateReader` liest sie zurück, und Expander wie `MixinSourceText` nutzen denselben Text. `DefinitionHandler` öffnet für ein generiertes Mitglied mit Ursprung in einer Bibliothek ein schreibgeschütztes virtuelles Dokument unter `socordia-mixin:/<Name>.scs?doc=<Dokument>` und setzt die Position auf den Membernamen; `TextDocumentSyncHandler` parst das Dokument, `MetadataSourceHandler` liefert den Text, und der Client registriert den Content-Provider. Belege: `MixinTypeTests.MixinType_CarriesTheDeclarationSource`, `MixinDefinitionTests.DefinitionOnAGeneratedMemberOfALibraryMixin_OpensTheMixinSource`.

## Compiler-Fehler, behoben (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Schnittstelle mit einem Mitglied:** Behoben – `CollectInterfacesListener` legt jedes Mitglied als `Public | Virtual | Abstract | HideBySig | NewSlot` auf der Schnittstelle an (ohne Rumpf), und `CollectFunctionsListener` überspringt es, statt es als statische Methode in den Globals-Typ zu legen und in `CompileFunctionsStage` an `node.Children[1]` zu scheitern. `ImplementInterfacesStage.ImplementMembers` markiert die passende Methode des implementierenden Typs als `Virtual | Final | HideBySig | NewSlot`; die Runtime baut daraus die Zuordnung (kein MethodImpl-Eintrag nötig). Ein Aufruf über eine Interface-Variable geht als `CallVirt` (`CallExpressionListener`). Geprüft mit `InterfaceTests`: `IShape.Area` ist abstrakt und virtual, `Square.Area` ist über die Schnittstelle gemappt, `areaOf(shape)` liefert 36 und 81, und `: System.IDisposable` lädt samt `Dispose`-Mapping.

- [x] **Fehlendes Makro-Argument:** Behoben – ein Parameter darf jetzt einen Default tragen (`macro assert(condition: bool, message: string = "assertion failed")`), ein Aufruf darf ihn weglassen, und der Expander setzt die Konstante ein. Ein fehlendes Argument ohne Default wird weiterhin am Aufruf gemeldet. Damit übersetzt `Socordia.Base`, und die fünf `DefaultImportTests` laufen grün.

- [x] **`unit`-Variable aus einer Zahl:** Behoben in `Socordia.Base/Units/SI.scs` – `let x: unit A = 1.0;` war die alte Syntax; ein Unit-Wert entsteht als `1.0<A>`. Dieselbe Datei rief `assert` ohne `#` auf, was ein Makro nie trifft.

- [x] **`override` erzeugt keine virtuellen Methoden:** Behoben – `CollectImplementationsListener.CreateMethod` setzt für einen Member mit `Modifier.Override` `Virtual` und `HideBySig`, aber kein `NewSlot`. Damit ersetzt die Methode den Slot des Basistyps, statt einen eigenen zu belegen: `override func GetHashCode() -> i32` überschreibt `System.Object.GetHashCode` und wird über eine `object`-Referenz aufgerufen (Test `OverrideTests`). Auf einem `static`-Member wird `override` ignoriert, weil es dort keinen Slot zu ersetzen gibt. `Hashing` nutzt das jetzt. Eine Property trägt das Flag noch nicht: ihre Accessoren entstehen in `CreateAccessor` ohne `Virtual`, was sich erst prüfen lässt, wenn die Sprache ein `virtual`-Member kennt.

- [x] **`default` ohne Typangabe:** Behoben – `Utils.CreateValue` nimmt einen erwarteten Typ entgegen, und `VariableDeclarationListener` (deklarierter Typ) sowie `ReturnStatementListener` (Rückgabetyp) geben ihn an `CreateDefault` weiter. `default(Type)` ruft jetzt den überladenen `default`-Operator des Typs (`operator func default() -> T`) ohne Argumente auf; `TryGetOperator` sucht dafür in einer eigenen nullstelligen Tabelle. `DefaultLiteralTests` prüft beide Formen. Für einen Referenztyp ist das Ergebnis `none` – und da ein Socordia-Struct als Klasse emittiert wird, auch für ein Struct (siehe „Konstruktor an einem Struct deklariert“).

- [x] **`T::new()` auf einem Wertetyp:** Behoben – `CallExpressionListener.CreateStaticExternalCall` liefert für `T::new()` ohne Argumente auf einem Wertetyp den Standardwert (`CreateDefaultOf`), weil die Laufzeit für ein Struct ohne parameterlosen Konstruktor genau das tut. Eine fehlende Entsprechung meldet der Aufruf jetzt als Fehler, statt als `null`-Wert weiterzulaufen: `CallInstruction` ist `Value?`, und `Utils.CreateCall` steht mit `none` ein. `System.HashCode::new()` und `System.DateTime::new()` übersetzen.

- [x] **`if` nahm den falschen Zweig:** `IfStatementListener` negierte die Bedingung vor `ForkIf`, das ohnehin bei wahrer Bedingung abzweigt. Dadurch lief der Rumpf bei falscher Bedingung, `else` bei wahrer, und der `!`-Check eines Parameters warf für jedes Argument außer `none`. Behoben, samt `ConditionTests`.

- [x] **Bedingung als Aufruf:** `if (f(x))` und `while (f(x))` scheiterten an der IR-Prüfung, weil die aufgerufene Instruktion nicht an den Block gehängt wurde. Behoben in `IfStatementListener`, `WhileStatementListener` und `DoWhileStatementListener`.

- [x] **Präzedenz von `&&` und `||`:** Behoben – `BinaryOpPrecedences` und `UnaryOpPrecedences` sind als durchgehende Tabelle nach C#-Vorbild neu gesetzt (höhere Zahl bindet fester: `.` 14, `::` 13, `**`/`^` 12, `*`/`/`/`%` 11, `+`/`-` 10, `..` 9, `as` 8, Vergleiche 7, `==`/`!=` 6, `&`/`|` 5, `&&`/`and` 4, `||`/`or` 3, `|>` 2, Zuweisungen 1; unäre Operatoren ab 15). `a == b && c != d` liest sich jetzt als `(a == b) && (c != d)`, `a || b && c` als `a || (b && c)`. `BooleanOperatorTests` hält das fest.

- [x] **`&&` und `||` waren keine Operatoren:** Behoben – beide sind jetzt kurzschließend übersetzt (`Utils.Values.CreateShortCircuit`): die linke Seite wird in eine lokale Kopie gelegt, `ForkIf` prüft sie, und die rechte Seite wird nur innerhalb des Zweigs übersetzt. `value != 0 && 100 / value > 10` teilt deshalb nicht durch null. Die Wortformen `and` und `or` sind dieselben Operatoren. `BooleanOperatorTests` prüft Wahrheitstafel, Kurzschluss und Gruppierung.

- [x] **`!` auf `bool`:** Behoben – `!x` wurde als bitweises `Not` übersetzt und war damit ein `int`, das eine Bedingung nicht akzeptiert. Für `bool` ist es jetzt `x == false`, für ganze Zahlen bleibt es das bitweise `Not`. Betraf die Makros `assert` und `unless`.

- [x] **`!=` auf `string`:** Behoben – `a != b` verglich den Inhalt und negierte das Ergebnis mit demselben bitweisen `Not`, also war das Ergebnis ein `int` und `if (a != b)` scheiterte („Expected value of type System.Boolean, but got int"). `a == b` funktionierte. Die Negation ist jetzt ebenfalls ein Vergleich. Betraf `Equality` mit einem `string`-Feld.

- [x] **Konstante Bedingung mit `return`:** Behoben – `BodyCompilation.ListenWithLocation` überspringt eine Anweisung, wenn der Block bereits durch `return`, `throw`, `break`, `continue` oder einen Sprung beendet ist; `BlockStatementListener` beendet die Schleife über die Anweisungen eines Blocks genauso. `if (!false) { return 1; } return 0;` übersetzt damit, und die tote Anweisung wird nicht hinter den Terminator geschrieben. `ConditionTests.ConstantCondition_KeepsTheBranchThatRuns` hält den Fall fest.

- [x] **`else` lief im `then`-Zweig mit:** Behoben – `IfStatementListener` legte den `else`-Rumpf in den Block *nach* dem `if`. Ein `then`-Zweig, der nicht zurückkehrte, fiel damit in den `else`-Rumpf: `if (c) { x = 1; } else { x = 2; }` ergab für `c == true` den Wert `2`. Jetzt bekommt jeder Zweig einen eigenen Block (`then`, `else`, `after`); ein Zweig, der nicht endet, springt nach `after`. Enden beide Zweige, bekommt `after` einen nicht erreichbaren `return` als Terminator. `ConditionTests.Else_RunsOnTheFalsePathOnly`, `BothBranchesReturn_LeaveTheCodeAfterTheIfUnreachable` und `BranchThatFallsThrough_ReachesTheCodeAfterTheIf` halten das fest.

- [x] **`implement` in einer Datei mit `module`:** Behoben – `Utils.GetTypeFromNode` sucht den Typ eines `implement`-Blocks auch im Namespace seines Moduls (`FindInModuleByName`). `ModuleImplementationTests` hält den Fall fest. Ohne `module`-Deklaration kompilierte dieselbe Datei schon vorher.

- [x] **Struct ohne parameterlosen Konstruktor:** Behoben – `CollectTypesStage` gibt jedem `StructDeclaration` zusätzlich zum Konstruktor über die Felder einen parameterlosen, wenn keiner deklariert ist. `Type::new()` baut damit die Instanz mit genullten Feldern. `CommonIR.GenerateEmptyCtor` nimmt für einen Wertetyp jetzt `this` als managed pointer, wie es `GenerateCtor` schon tat. `StructConstructorTests` und `FieldAccessTests.StructWithoutConstructor_GetsTheGeneratedOne` halten das fest.

- [x] **Unbekannter Basisname wurde still durch `System.Object` ersetzt:** `class Derived : Open` ohne passenden `import` erzeugte `Derived` mit Basis `System.Object` und ohne Fehler. Ursache: Der Fehler hing am Basisnamen, und `Driver` sammelt Fehler nur aus dem Deklarationsbaum. Behoben, indem `ImplementInterfacesStage` den Fehler am Deklarationsknoten meldet (`Type 'Open' not found`). Basisklassen aus referenzierten Assemblies werden korrekt aufgelöst, wenn sie importiert sind und die Assembly einen eigenen Namen hat (`--root-namespace`).

## Structs als echte Wertetypen (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Struct wird als Wertetyp emittiert.** `ImplementInterfacesStage` setzte für jeden Typ die Basisklasse auf `Object` – auch für ein Struct, das `CollectStructsListener` als `System.ValueType` anlegt. Damit landete jedes Struct als Klasse in den Metadaten (`IsValueType == false`). Für einen Wertetyp bleibt die Basisklasse jetzt stehen; `StructValueTypeTests.Struct_IsAValueType` prüft `IsValueType` und die Basisklasse.
- [x] **Konstruktor an einem Struct deklariert.** `implement Sized { constructor(w: i32) { W = w; } }` scheiterte an der IR-Prüfung ("obj == null || obj.ResultType.IsPointerOrObject()"). Der Empfänger einer Member-Funktion ist jetzt für einen Wertetyp ein managed pointer (`CollectImplementationsListener.ReceiverOf`), wie ihn `CommonIR.GenerateCtor` schon benutzte. `StructValueTypeTests` prüft den deklarierten und den erzeugten parameterlosen Konstruktor.
- [x] **Aufruf auf einer Struct-Instanz.** Ein Member eines Structs nimmt den Zeiger auf den Wert. `CallExpressionListener.CreateInstanceCall` gibt der Variablen ihren Slot, und alles andere (Parameter, Aufrufergebnis, geklammerter Ausdruck) wird in eine lokale Kopie geschrieben, deren Adresse der Aufruf bekommt. Damit schreibt eine mutierende Methode den Wert auch wirklich (`StructValueTypeTests.MutatingMember_ChangesTheValue`).
- [x] **`default` eines Structs.** `let p: Point = default;` liefert jetzt den genullten Wert statt `none`, weil das Struct ein echter Wertetyp ist (`StructValueTypeTests.Default_IsTheZeroedValue`).

## Aufrufe als Werte (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Aufruf in `return`-Position.** `return f(x);` scheiterte für einen freien Funktionsaufruf an der IR-Prüfung ("Operand must belong to this method and remain attached"), weil `CreateStaticContainingTypeCalls` und `CreatePrintCalls` die `CallInst` direkt anlegten statt über den Builder, der sie an den Block hängt. Beide gehen jetzt über `IRBuilder.CreateCall`. `CallShapeTests.Call_InReturnPosition_IsAttached` hält das fest.
- [x] **Aufruf als Argument.** `f(g(x))` und `f(a + b)` scheiterten aus demselben Grund; ein Argument, das eine Instruktion ohne Block ist, wird vor dem äußeren Aufruf in den Block gehängt.
- [x] **Member auf einem Aufrufergebnis.** `make().Get()` und `(Pair::new(4, 5)).Sum()` liefen in eine Endlosrekursion, weil `CreateInstanceCall` einen Aufruf, der selbst die linke Seite des `.` ist, als Member-Aufruf auf sich selbst behandelte. Beide Pfade verlangen jetzt, dass der Aufruf die rechte Seite des Operators ist.
- [x] **Präzedenz von `::` und `.`.** `Type::new(...).Member()` parste als `Type::(new(...).Member())`, weil `::` lockerer band als `.`. `::` bindet jetzt fester (14) als `.` (13), sodass die Kette ohne Klammern das tut, was sie liest. Die Tabelle in `learn/extended/operator-overloading.md` ist entsprechend gedreht.

## BCL-Mitglieder und Zeichenketten (aus [ROADMAP.md](./ROADMAP.md))

Der Eintrag „Mitglieder von BCL-Typen“ ist in der Roadmap auf den Teil eingekürzt, der noch offen ist (verschachtelte Typnamen).

- [x] **Mitglied eines BCL-Typs.** `s.Length` meldete "Length is not a member of type String", weil ein primitiver Typ kein `TypeDef` ist und die Membersuche deshalb gar nicht erst begann. `Utils.ImportRuntimeType` bildet einen primitiven Typ auf den Typ der Runtime ab (`String` → `System.String`, `Int32` → `System.Int32`, …) und `CreateMemberAccess` sucht die Mitglieder dort; `CallExpressionListener.CreateInstanceCall` tut dasselbe für `value.ToString()` und `text.ToUpper()`. Die Sonderbehandlung von `.Length` fällt jetzt auf den allgemeinen Member-Zugriff zurück, statt einen Fehler zu melden, und nur ein echtes Array nimmt den IR-Befehl für die Länge. `StringTests` prüft `Length`, `ToUpper`, `ToLower`, `Trim`, `Contains` und `ToString`.
- [x] **`+` mit einer Zeichenkette verkettet.** Bisher war `+` auf `string` unbekannt. `Utils.AsText` macht aus der anderen Seite den Text ihres Laufzeittyps (über dessen `ToString`) und der Ausdruck wird zu `System.String::Concat`; für einen Wertetyp geht der Wert vorher in eine lokale Kopie, weil sein `ToString` den Zeiger auf den Wert nimmt. `"v=" + 42` ergibt `"v=42"`, und weil das Ergebnis wieder ein `string` ist, funktioniert `("v=" + value).Length` (`StringTests.Plus_JoinsLeftToRight`, `Plus_YieldsAString_WithItsOwnMembers`).
- [x] **`ToString` als Standardmixin.** `ToString.scs` baut den Text aus Typname und Feldern und ist damit der Grund, warum `"point: " + p` für einen eigenen Typ funktioniert. Der Mixin selbst ist in Schritt 5 der Roadmap beschrieben, weil dieser Schritt mit `Serialize` noch offen ist.

## Qualifizierte Typnamen, primitive Namen und Zuweisbarkeit

Diese Punkte waren nötig, um einen Mixin zu schreiben, der über die BCL Binärdaten schreibt (`Packable`, siehe Schritt 5 der Roadmap).

- [x] **Qualifizierter Typname links von `::`.** `System.IO.BinaryWriter::new(...)` endete in "Unsupported binary operator '.'", weil `::` fester band als `.` und die Kette deshalb als `System.IO.(BinaryWriter::new(...))` gelesen wurde. `BinaryOpPrecedences.FunctionCalls` ist jetzt gleich `Dot` (13), und weil der Parser bei gleicher Präzedenz linksassoziativ weiterliest, stimmen beide Formen: `((System.IO).BinaryWriter)::new(...)` ist ein qualifizierter Typ mit seinem statischen Mitglied, `(Type::new(...)).Member()` bleibt ein Mitglied der neuen Instanz. `CallExpressionListener.ResolveType` konnte den qualifizierten Namen schon lesen. Geprüft mit `System.IO.MemoryStream::new()` und `System.IO.BinaryWriter::new(stream)`.
- [x] **`u8`, `u16`, `u32` und `u64` als Typnamen.** `func f(data: u8[])` meldete "Type 'u8[]' not found", weil `Utils.Primities` nur die vorzeichenbehafteten Namen kannte; `i8` war dort außerdem auf `Byte` statt auf `SByte` abgebildet. Die Tabelle ist jetzt `TypeDeducer.TypenameTable`, die es schon vollständig gab, sodass die beiden nicht mehr auseinanderlaufen können (`StringTests` benutzt `u8[]`, `StringTests.Length_OfAnArray_IsItsElementCount`).
- [x] **Zuweisbarkeit von Argumenten.** `BinaryWriter::new(memoryStream)` fand keinen Konstruktor, weil die Prüfung `parameter.Type.IsAssignableTo(argument.ResultType)` lautete und damit fragte, ob der Parameter zum Argument passt. Die Methode war zudem eine Extension auf `TypeDef`, die von Cilicas eigener `TypeDesc.IsAssignableTo` verdeckt wurde — die Prüfung lief also nie wie gedacht. `ImplicitTypeCastTable.CanAssignTo(from, target)` ist jetzt eine gewöhnliche statische Methode (`from` = Typ des Werts). Später kamen Zahlen-Erweiterung und Box nach `obj` hinzu (siehe „Implizite Erweiterung und Boxing“); ein `implicit`-Operator bleibt unberücksichtigt. Die alte CastMap war zusätzlich verdreht (`TryGetValue(toCast)` statt `TryGetValue(from)`) und ist entfernt; `VariableDeclarationListener` akzeptiert einen abgeleiteten Wert jetzt für den deklarierten Basistyp.
- [x] **Überladungswahl bevorzugt den exakten Treffer.** `writer.Write(value)` mit einem `i32` wählte `Write(double)`, weil ein `i32` auch dorthin konvertiert und die erste Überladung des Typs genommen wurde; die IR-Verifikation lehnte den Aufruf danach ab. `CallExpressionListener.PickBest` nimmt den Kandidaten, dessen Parametertypen exakt zu den Argumenten passen, und erst sonst den ersten passenden. Gilt für Instanzaufrufe, Konstruktoren und statische Aufrufe.

## `Packable` und die Platzhalter `$fieldWrite`/`$fieldRead` (aus [ROADMAP.md](./ROADMAP.md))

- [x] **`$rule` und `$code` im Mixin-Expander.** Der Expander kennt nur noch den Mechanismus: `$fields` wiederholt einen Block je Feld, `$field`/`$fieldType`/`$elementType` sind Name, deklarierter Typ und Elementtyp eines Arrays, und `$code(side, ausdruck)` wird durch den Körper der Regel ersetzt, die der Mixin selbst mit `$rule(side, Typ) { … }` deklariert. Ausgewählt wird ein exakter Typname zuerst, dann `*[]` für Arrays, dann `*`; in einer Array-Regel matcht ein verschachteltes `$code` gegen den Elementtyp, und `$value` wird durch den Ausdruck ersetzt. Die Regel-Erklärungen liest der Expander aus dem Mixin-Quelltext (`RulesOf`) und entfernt sie vor der Expansion (`WithoutRules`); `TypeMemberParser` überspringt einen `$`-Platzhalter an Mitgliedsposition, damit die Deklaration parsebar bleibt. Sämtliches Wissen über `BinaryReader`/`BinaryWriter` steht damit im Mixin selbst: `Packable` deklariert je Seite und Typ eine Regel, inklusive der Array-Schleife.
- [x] **Ein Mixin mit eigenen Regeln, unabhängig von Binaerdaten.** `Fixtures/Mixins/custom-rules.scs` deklariert einen Mixin, der Text aus den Feldern baut (`"number"`, `"text"`, `"other"`), und `PackableMixinTests.FieldCode_ComesFromTheRulesOfTheMixin` prüft das Ergebnis (`"number, text"`). Das belegt, dass der Mechanismus generisch ist und die Semantik im Mixin liegt.
- [x] **`Packable` als Standardmixin.** `Packable.scs` erzeugt `Pack() -> u8[]` und `Unpack(data: u8[])` und läuft über `$fields`. `Pack` schreibt die Felder in Deklarationsreihenfolge mit einem `System.IO.BinaryWriter` über einen `System.IO.MemoryStream` und gibt die Bytes zurück, `Unpack` liest sie mit einem `System.IO.BinaryReader` zurück. `PackableMixinTests` prüft das Byte-Layout (i32, f64, längenpräfigierter String, bool), den Rundlauf für eine Klasse und einen Struct und ein verschachteltes Feld (`Box` enthält ein `Size`), dessen Bytes mit Längenangabe davor im Strom stehen.
- [x] **Die Länge eines Arrays ist ein `i32`.** `CreateArrayLen` liefert einen nativen Integer, der überall dort abgelehnt wurde, wo ein `i32` erwartet wird — `writer.Write(values.Length)` meldete „No matching member 'Write'". `Utils.CreateValue` konvertiert den Wert jetzt nach `Int32`, wie es die Doku zu `Length` verspricht.

## Arrays in `Packable` und `T[n]` (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Ein Array mit Laufzeitlänge anlegen: `T[n]`.** `[1, 2, 3]` braucht eine konstante Anzahl, und `new T[n]` gibt es in der Sprache nicht. `CreateArrayAccess` liest die linke Seite deshalb zuerst als Typ: steht dort ein Name, der nicht als Wert im Scope ist und der sich als Typ auflösen lässt, erzeugt `i32[n]` ein Array mit `CreateNewArray`. `Size[n]` funktioniert genauso. Ein Bezeichner, der wie ein Typ heißt, aber als Variable im Scope ist, wird weiterhin indiziert (`Utils.ResolveTypeName` mit `Utils.TryGetTypeFromNode` als stiller Variante der Typauflösung).
- [x] **Index auf einem Mitglied: `instance.Member[i]`.** Der Parser hängt den Postfix-Index an den letzten Namen, sodass `shelf.Ids[0]` als `shelf.(Ids[0])` ankam und in `PrimType.get_Methods()` mit einer `InvalidOperationException` endete. `CreateBinary` behandelt `.` mit einem Index auf der rechten Seite jetzt als Index auf dem Mitglied; `FindIndexer` gibt für einen primitiven Typ `null` zurück, statt dessen Mitglieder abzufragen. `CreateArrayAccess` und der neue `CreateArrayElementAccess` teilen sich den Element-Zugriff.
- [x] **Index auf einem Mitglied schreiben: `instance.Member[i] = value`.** `EmitMemberStore` erwartete rechts von `.` einen Feldnamen und meldete bei `shelf.Items[0] = v` „Expected a field name after '.'“. `EmitMemberElementStore` liest das Mitglied über sein Feld oder seinen Getter (auch `self.Member[...]` und `super.Member[...]`) und schreibt das Element in das Array oder in den Indexer des Werts; `instance.Member[i] += v` läuft denselben Weg. Gilt für Felder und Properties, auch wenn die Property wiederum einen Indexer zurückgibt. Tests: `IndexerTests.IndexedPropertyAndField_CanBeReadAndWritten` und `IndexedProperty_InsideTheType_UsesTheSelfReceiver`, Fixture `indexer_member.scs`.
- [x] **Arrays in `Packable`.** Ein Array-Feld schreibt zuerst die Elementanzahl und dann jedes Element: ein Element vom Typ, den der Writer selbst schreibt, direkt, ein packbares Element über sein `Pack` mit eigener Längenangabe davor. Gelesen wird die Anzahl zuerst, dann legt `mut T[count]` das Array an und jedes Element wird hineingelesen; ein packbares Element über eine Kopie, die zurück in das Array geschrieben wird. `PackableMixinTests.Pack_WritesTheElementsOfAnArray` prüft das Layout für `Size[]` und `i32[]`, `Unpack_ReadsAnArrayOfPrimitivesAndOfPackableTypes` den Rundlauf. Seit #257 ist `Pack()` ein unveränderliches `u8[]`; `BinaryWriter` und `MemoryStream` nehmen ein CLR-Array, deshalb kopiert der Mixin die Bytes mit `[..]` in ein `mut u8[]`.

## Geprüfte Roadmap-Punkte ohne Fehler (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Klassen erzeugen keine Ausgabe.** Der Eintrag war nur eine Notiz: `class Point { let X: i32; let Y: i32; }` erzeugt eine DLL. Der alte Eintrag beruhte auf einer Deklaration ohne `let`, also einem Syntaxfehler.
- [x] **`unit cm`-Parameter schlägt fehl.** `func unit(x: unit cm) -> none { }` führt nicht mehr zu einer `NullReferenceException`, sondern kompiliert. Offen bleibt eine Sprachgrenze: `unit` ist ein Keyword, deshalb lässt sich eine so benannte Funktion nicht aufrufen (`unit(2<cm>)` meldet „Unexpected Expression unit").

- [x] **Untypisierte lokale Variable aus Aufruf.** `let x = f(); while (i < x) …` scheiterte an der IR-Prüfung („Stored value must match the element stack type“). Ursache war dieselbe wie bei den Aufrufen als Werte: die `CallInst` eines freien Funktionsaufrufs wurde direkt angelegt statt über den Builder und hing damit an keinem Block, sodass der Wert der lokalen Variablen nicht zu ihrem Elementtyp passte. Mit `CallShapeTests.Local_FromACall_KeepsItsTypeInALoop` geprüft (`while` und `do`-`while`, Grenze aus einem Aufruf). Der verwandte Fall `#repeat(f())` läuft ebenfalls.
  - Weiterhin offen und nicht Teil dieses Punktes: `for (i in 0..n)` stürzt mit einer `NullReferenceException` ab, weil der `for`-Lauf über eine Range noch nicht übersetzt wird.

## `for`-Schleife über eine Range (#195, aus [ROADMAP.md](./ROADMAP.md))

- [x] **`for x in a..b` übersetzt.** Bis dahin kannte kein Listener ein `ForStatement`, deshalb endete die Schleife in einer `NullReferenceException`. `ForStatementListener` übersetzt sie in einen Block-Graph: beide Grenzen werden einmal ausgewertet und in Lokale gelegt, der Schritt ist `1` oder `-1` (je nach Reihenfolge der Grenzen), und die Abbruchbedingung lautet `x * step <= end * step` — damit deckt eine einzige Schleife beide Richtungen ab, ohne den Rumpf zu duplizieren. `continue` springt auf den Schritt-Block, nicht auf die Bedingung; `break` verlässt die Schleife. Beide Grenzen sind inklusiv (`1..4` läuft viermal), gleiche Grenzen laufen einmal.
- [x] **Fehler früh und ohne halb gebauten CFG.** Ungültige Grenzen (keine Ganzzahlen, z. B. Units) und ein bereits vergebener Name des Schleifenvariablen werden geprüft, **bevor** Blöcke angelegt werden; vorher blieben vier Blöcke ohne Terminator zurück und die IR meldete nur „Block must contain a terminator".
- [x] **Zahl mit folgendem Namen.** `for x in 3..1 total = total + x;` scheiterte am Parser („Unknown Literal total"), weil nach einer Zahl jedes Identifier-Token als Literal-Suffix gelesen wurde — auch mit Leerzeichen dazwischen. Der Parser verlangt jetzt, dass der Suffix direkt anschließt (`1024us` bleibt ein Suffix, `1 total` nicht).
- Tests: `ForLoopTests` (14) prüft aufsteigend, absteigend, bis Null, gleiche Grenzen, `break`, `continue`, einmalige Auswertung der Grenze, Verschachtelung, Label, Typangabe, klammerlosen Rumpf und die beiden Fehlerfälle.
## Implizite Erweiterung und Boxing (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Eine Zahl wird erweitert, wo ein weiterer Typ erwartet wird.** `let x: i64 = 3;` scheiterte an der IR-Prüfung („Stored value must match the element stack type“), `Take(3)` mit `i64`-Parameter meldete „No matching overload“. `Utils.ConvertTo(value, target, compilation)` erzeugt jetzt die Umwandlung, und `ImplicitTypeCastTable.IsWidening` entscheidet, ob es eine gibt. Die Erweiterung greift an jeder Stelle, an der ein Wert abgelegt wird: Deklaration, Zuweisung an eine Variable, Feld, Property-Setter, Array-Element, Argument eines Aufrufs, Argument eines Konstruktors und Rückgabewert. Die Regeln sind die impliziten Zahlen-Umwandlungen von C# (`i8` bis `i64` und `f32`/`f64`, `u64` nach `f32`/`f64`).
- [x] **Zwei Zahlen verschiedener Typen werden auf einen gemeinsamen Typ erweitert.** `base + 1` mit `base: i64` endete in „Invalid operand types in BinaryInst“, weil `CreateAdd` zwei verschiedene Typen bekam. `CommonNumericType` wählt den engsten Typ, in den beide passen (`i32 + i64` → `i64`, `i32 + f32` → `f32`), und zwar aus der engsten Ordnung heraus — die erste Fassung nahm den *weitesten* Treffer und machte `i64 + i32` zu `f64`. Zwei Ganzzahlen werden nie zu einem Fließkommatyp erweitert, damit keine Präzision still verloren geht; ein Paar ohne gemeinsamen Ganzzahltyp (`u8` mit `i16`) meldet „Cannot apply '+' to 'Byte' and 'Int16': they have no common type“, statt den Emitter mit einer Ausnahme zu beenden.
- [x] **Ein Wertetyp erreicht `obj` über ein Box.** Ein `obj`-Parameter nahm keinen `i32` an, weil keine Box erzeugt wurde. `ConvertTo` emittiert jetzt `CilIntrinsic.Box`, und `ImplicitTypeCastTable.IsBoxing` erkennt den Fall. Damit der Wert sich wie sein eigener Typ verhält, ruft `CallExpressionListener` ein virtuelles Mitglied eines Referenztyps über `CreateCallVirt` auf; vorher ging `boxed.ToString()` mit `obj` als `call System.Object::ToString` heraus und lieferte „System.Int32“ statt „42“. Ein Wertetyp bleibt beim direkten Aufruf, weil er einen Zeiger auf den Wert braucht.
- [x] **Nur was der Emitter kann, wird angeboten.** Der Emitter von Cilica kann `u8`, `u16` und `u32` nicht in einen breiteren Ganzzahltyp erweitern („Operation is not valid due to the current state of the object“). `ImplicitTypeCastTable.CanEmitWidening` lässt diese Fälle deshalb gar nicht erst zu, damit ein Typfehler gemeldet wird, statt beim Emittieren abzubrechen; in die Fließkommatypen funktioniert die Erweiterung. Der Rest steht als offener Punkt in der Roadmap.
- Tests: `ImplicitConversionTests` (15) prüft Deklaration, Zuweisung, Argument, Rückgabewert, Feld, Konstruktor, Array-Element, gemischte Arithmetik, gemischten Vergleich, Ganzzahl nach Fließkomma, Boxing als Argument und als lokale Variable sowie die drei Fehlerfälle (Verengung, unsignierte Erweiterung, unsignierte Promotion). Dokumentiert in `learn/the-basics/data-1/casting.md`.
## Felder und Properties eines Structs schreiben

- [x] **Ein Feld eines Wertetyps wird über einen Zeiger geschrieben.** `p.X = 5;` endete in der IR mit „obj == null || obj.ResultType.IsPointerOrObject()“, weil `CreateFieldStore` einen Zeiger verlangt und die Instanz als geladener Wert ankam — bei einem Struct ist das nur eine Kopie. `Utils.StorageOf` liefert jetzt den Speicher eines Bezeichners (Slot einer Variablen, Argument eines Parameters), und `BinaryOperatorListener.EmitMemberStore` schreibt über ihn. Ein Ausdruck ohne Speicher (`make().X = 5;`) meldet „Cannot write to a member of 'Point' here; store the value in a variable first“, weil ein Schreibzugriff auf eine Kopie bedeutungslos wäre.
- [x] **Ein Struct-Parameter bekommt eine eigene Kopie.** Ein by-value übergebener Struct hat im Rumpf keinen Speicher, auf den ein Zeiger zeigen kann: `p.X = 5;` und `p = Point::new();` stürzten ab, und ein Property-Getter über einen Parameter meldete „Argument 0 must match the parameter type“. `CompileFunctionsStage` legt für einen by-value Struct-Parameter jetzt eine lokale Kopie an und meldet sie im Scope an. Das entspricht der Semantik von C#: der Rumpf arbeitet auf der eigenen Kopie, der Aufrufer sieht keine Änderung. Ein `out`-Parameter bleibt beim Argument, weil er bereits ein Zeiger ist.
- [x] **Ein Property-Accessor bekommt denselben Zeiger.** `p.Doubled` scheiterte an jedem Struct-Empfänger, auch an einer lokalen Variablen, weil `Utils.CreateMemberAccess` den geladenen Wert übergab; `ReceiverOf` gibt dem Accessor aber `Point&`. Der Lesezugriff läuft jetzt über `Utils.ReceiverStorage`: der Speicher des Empfängers, oder eine lokale Kopie, wenn der Ausdruck keinen hat (`Point::new().Doubled`).
- Tests: `StructValueTypeTests` (4 neu) prüft Feld-Schreibzugriff auf Lokaler und Parameter, Property-Lesen auf Lokaler und Parameter, den Property-Setter und die Property eines Temporärs. Dokumentiert in `learn/the-basics/data-1/structs.md`.
## `as` und die Zuweisung an eine Schnittstelle

- [x] **`as` fragt den Laufzeittyp.** `other as Point` endete in der IR-Meldung „typeL == typeR || …“, weil `CreateCast` nur Einheiten kannte. `Utils.CreateCast` entscheidet jetzt nach der Art des Ziels: zwei Referenzen ergeben `CreateAsInstance` (der Wert selbst oder `none`), ein Referenzwert auf einen Wertetyp wird entpackt (`CreateUnboxObj`), ein Wertetyp auf `obj` wird geboxt, und `none` bleibt `none` bei einer Referenz, während `none as Point` ein Fehler ist (ein Wertetyp hat kein `none`). Der Entpackvorgang wirft „InvalidCastException“, wenn die Box einen anderen Typ hält — das ist die Semantik eines Unboxing-Casts in C#.
- [x] **Ein Typ ist dort einsetzbar, wo seine Schnittstelle erwartet wird.** `let shape: IShape = square;` meldete „Type mismatch“, weil `ImplicitTypeCastTable.CanAssignTo` nur die Basis-Kette prüfte (`TypeDef.Inherits`) und eine Schnittstelle dort nicht auftaucht. `CanAssignTo` fragt jetzt zusätzlich `Implements`, das die Schnittstellenliste des Typs und seiner Basen durchsucht. Damit funktioniert auch ein Argument: `areaOf(square)` findet die Überladung mit `IShape`.
- [x] **Die Schnittstellen werden vor den Rümpfen angehängt.** `Square.Interfaces` war beim Übersetzen der Funktionsrümpfe noch leer, weil `ImplementInterfacesStage` nach `CompileFunctionsStage` lief — die Zuweisung an eine Schnittstelle konnte deshalb gar nicht greifen. Die beiden Stages sind in `Driver` getauscht; `ImplementInterfacesStage` setzt nur die Schnittstellenliste und die Methodenattribute (`virtual final newslot`), braucht also keinen Rumpf. Als Nebeneffekt steht auch die Basisklasse schon fest, wenn ein Rumpf ein geerbtes Mitglied aufruft.
- [x] **`System.IComparable` ist implementierbar.** `: System.IComparable` mit `func CompareTo(other: obj) -> i32` und `let that = other as Sorted;` wird als echte Schnittstelle emittiert; `compareByInterface(7, 3)` liefert `4`, `compareByInterface(3, 7)` liefert `-4`. Der Aufruf über die Schnittstelle wird auf dem Laufzeittyp dispatcht. Die generischen Schnittstellen `IEquatable<T>` und `IComparable<T>` werden inzwischen von den Standardmixins `Equality`/`Comparable` implementiert.
- Tests: `CastTests` (5) prüft Entpacken, den Wurf bei falscher Box, eine Referenz derselben Art, `none` bei fehlendem Typ und das Boxen eines Wertetyps. `InterfaceFromSourceTests` (3) prüft die Zuweisung an eine Schnittstelle über Variable und Argument, `System.IComparable` mit `CompareTo(obj)` und `value as IShape` für einen Typ, der sie nicht implementiert. Dokumentiert in `learn/the-basics/data-1/casting.md` und `learn/mixins.md`.
## `$`-Platzhalter in Namens- und Typposition

- [x] **Ein Parameter steht dort, wo ein Name oder ein Typ erwartet wird.** `$member` gab es nur in Ausdrücken, sodass `func $member()` und `-> $target` beim Parsen scheiterten ("Expected Identifier … as TypeLiteral, but got ->"). Der Parameter-Kind `type` war damit unbenutzbar. `ParsingHelpers.Name` liest ein optionales `$` vor dem Bezeichner und behält es im Text (`$member`), `TypeNameParser` erzeugt für `$target` einen `SimpleTypeName("$target")`. Der Expander ersetzt den Platzhalter textuell im Mixin-Quelltext, bevor er ihn liest (`source.Replace("$" + parameter.Name, value)`) — danach steht dort ein echter Name bzw. Typ. Betroffen waren die Namensstellen in `VariableStatementParser`, `TypeMemberParser` (Property) und `ParameterDeclarationParser`. `SignatureParser` nutzt `AnyName`, weil eine Deklaration dort auch ein Keyword als Namen führen darf (`macro set(...)`: `set` ist ein Keyword); die strenge Variante hatte diesen Test gebrochen.
- [x] **Ein Feld in `implement SELF` gehört zur Typdeklaration.** `implement SELF { let Count: i32; }` verlor das Feld still: der Expander machte daraus einen eigenen `implement`-Block im Dokument, und der Collector liest die Felder einer Klasse aus ihrer **Deklaration**, nicht aus einem `implement`-Block. Deshalb meldete jeder Zugriff "Type 'Point' has no member 'Count'". `MixinExpander.MoveFieldsTo` (bei `includes` an der Deklaration) und der innere Umlauf von `ExpandImplementation` heben ein `VariableStatement` jetzt in die Typdeklaration, sodass ein Mixin seine Felder auch im `implement SELF` schreiben kann — und damit mit einem `$`-Namen.
- Tests: `MixinPlaceholderTests` (3) prüft den Platzhalter in Namensposition, in Typposition und das Feld aus `implement SELF`. Zur Laufzeit geprüft: `Point includes Fielded(Count)` hat die Felder `X` und `Count`, `p.Count()` liefert `1` und `p.Count` den Feldwert. Dokumentiert in `learn/mixins.md`.
## `Serialize` als Standardmixin

- [x] **`Serialize` schreibt Typname und Feldnamen.** `Serialize.scs` erzeugt `Serialize() -> string` und baut den Text mit `"SELF(" + $fields(' + ", " + ') { "$field=" + $field } + ")"`. Der Feldname steht in einem String-Literal, das der Expander textuell füllt, sodass `Point` mit `X` und `Y` zu `Point(X=1, Y=2)` wird und `Named` mit `Id` und `Title` zu `Named(Id=7, Title=abc)` — der Text trägt damit mehr Information als `ToString`, das nur die Werte schreibt. Ein Feld muss Text werden können; das leistet `+` mit einem String über die `ToString` seines Laufzeittyps.
- [x] **Offen: `ignore_fields: bool`.** Die Skizze in `learn/mixins.md` sah einen Parameter vor, der statt der Felder die Properties serialisiert. Dafür fehlt ein `$properties`-Platzhalter im Expander; der Parameter ist deshalb nicht deklariert, statt still ignoriert zu werden. Der Punkt steht in der Roadmap.
- [x] **Doku richtiggestellt.** `learn/mixins.md` führte `Serialize` noch als geplant und zeigte als Beispiel für `implements`/Attributeen eine leere `Serialize`-Skizze mit `return "";`. Das Beispiel ist jetzt der echte Aufbau eines Mixins mit Attribute und `implements` (gegen den Compiler geprüft: das Attribut landet am Zieltyp, `SerializableAttribute` in den Metadaten), und das Argument-Beispiel nennt mit `Tolerance(3)` ein Mixin, das es gibt.
- Tests: `StandardMixinTests.Serialize_WritesTheFieldNames` prüft Klasse und Struct (`Record(Id=7, Title=abc)`, `Vec2(X=1, Y=2)`).
## `Deserialize` und zwei stille Fehler im Mixin-Expander

- [x] **`Deserialize` liest den Text von `Serialize` zurück.** `Deserialize(text: string)` überspringt Typnamen und Klammern und läuft den Rumpf mit einem Cursor ab: `__from = body.IndexOf("=", __from) + 1` steht vor dem Wert, `__to = body.IndexOf(", ", __from)` hinter ihm, und der Wert selbst wird über `$code(read, $field)` von der Regel des Feldtyps gelesen (`System.Int32::Parse`, `System.Boolean::Parse`, `System.Convert::ToString` auf der Schreibseite). Beide Cursor stehen **außerhalb** von `$fields`, denn ein Block deklariert einen Namen einmal. Der Rundlauf ist geprüft: `Two(5, 6)` → `Two(A=5, B=6)`, `B(true, "abc", 7)` → `B(Flag=True, Label=abc, Count=7)`.
- [x] **Fließkommazahlen bleiben draußen.** `f64` schreibt `1,5`, weil `ToString` die Kultur der Maschine nimmt; ein Textformat, das je nach Rechner anders aussieht, ist keines. `Serialize`/`Deserialize` deklarieren für `f32`/`f64` deshalb keine Regel, und wer ein solches Feld serialisieren will, bekommt jetzt eine Meldung (siehe unten). Für Binärdaten bleibt `Packable`. Statische Felder (`CultureInfo::InvariantCulture`) sind inzwischen umgesetzt (siehe „Statische Felder“); die `f32`/`f64`-Regeln fehlen weiterhin.
- [x] **Eine fehlende Regel wird gemeldet.** Blieb für ein `$code` kein `$rule` übrig, wurde der Platzhalter in den generierten Quelltext geschrieben und die Kompilierung endete weit entfernt in „The method or operation is not implemented“. `ExpandCodes` meldet jetzt `Mixin 'Serialize' has no 'text' rule for the type 'f64' of field 'Ratio' on 'F'.` und setzt an die Stelle einen leeren Text, damit dies die einzige Meldung bleibt. Dafür sind `RepeatPerField`, `PerField` und `ExpandCodes` Instanzmethoden geworden.
- [x] **Eine zweite Deklaration im selben Block wird gemeldet.** `let mut end = 3; let mut end = 8;` lieferte stillschweigend `3`: `Scope.Add` gab `false` zurück und `VariableDeclarationListener` verwarf die Erklärung. Jetzt meldet der Listener „The name 'end' is already declared“ (wie die `for`-Schleife). Ein verschachtelter Block darf den Namen weiterhin verdecken, weil `Scope.Contains` nur den eigenen Block prüft.
- [x] **Ein nicht parsbares Aufrufargument stürzt nicht mehr ab.** `f(", ", from)` (`from` und `to` sind Keywords) brachte den Parser mit einer `NullReferenceException` in `CallExpression..ctor` zum Absturz: `Expression.ParseList` legt für ein unparsbares Argument `null` in die Liste, und `Children.Add` wirft darauf. `CallExpression` filtert die `null`-Einträge nun aus; der Parse-Fehler war zu diesem Zeitpunkt bereits gemeldet.
- Tests: `StandardMixinTests.Deserialize_ReadsTheTextBack`, `FeatureTests.DeclaringANameTwice_ReportsIt`, `MixinTests.FieldCode_WithoutAMatchingRule_IsReported`, Suiten 303 + 136 grün.
## `DebugPrint`, Vorwärts-Typen und `SELF` in der Ausgabe

- [x] **`DebugPrint` als Standardmixin.** `DebugPrint.scs` schreibt Typname und Felder wie ein Debugger: `Point { X = 1, Y = 2 }`, ein Feld eines eigenen Typs über dessen eigenes `DebugPrint` (`Box { Size = Size { W = 3, H = 4 }, Label = x }`). Anders als `Serialize` ist der Text nicht zum Zurücklesen gedacht, deshalb nimmt er `f32`/`f64` mit, deren Text von der Kultur der Maschine abhängt. Der Text eines Feldes ist ein Ausdruck, ein Array-Feld ist deshalb nicht abgedeckt, und ein Feldtyp ohne `DebugPrint` wird gemeldet.
- [x] **`SELF` in der Ausgabe ist der Typname.** In allen Wegen geprüft — `class X includes …`, `implement X includes …;`, verschachtelt, aus einer referenzierten Bibliothek — steht im erzeugten Text der Name des Typs (`Point { X = 5 }`), nie der Platzhalter. Ein `implement Shop.Point includes …;` scheiterte dagegen ganz: die Typen sind unter ihrem **einfachen** Namen abgelegt, `_types.TryGetValue("Shop.Point")` fand nichts, und der Mixin meldete „needs the declaration of that type“. Der Expander fällt jetzt auf das letzte Namenssegment zurück und setzt `targetName` auf den einfachen Namen, sodass die Ausgabe `Point { X = 5 }` lautet statt `Shop.Point { X = 5 }` (`MixinTests.Self_BecomesTheNameOfTheType`).
- [x] **Ein Feldtyp darf später deklariert sein.** `let Inner: Vec2;` mit `Vec2` weiter unten in der Datei meldete „Type 'Vec2' not found": die Felder wurden beim Anlegen jedes einzelnen Typs erzeugt, in Dateireihenfolge, sodass ein späterer Typ noch nicht existierte. `CreateInstanceFields` läuft jetzt in `CollectTypesStage` einmal über alle Typen, nachdem sie alle angelegt sind (`FeatureTests.FieldType_DeclaredLater_IsFound`). Der Fehler war unabhängig von Mixins und traf jedes Feld auf einen später deklarierten Typ.
- [x] **Keine Folgefehler mehr nach einem gescheiterten Ausdruck.** `"x=" + fehlt` meldete zusätzlich „Cannot turn 'Void' into text for `+`"; eine bereits gemeldete Seite gibt jetzt still `none` zurück, sodass nur die Ursache steht. Und ein Mitglied auf einem Array meldet „An array has no member 'DebugPrint'" statt „No matching overload of 'DebugPrint'".
- Tests: `StandardMixinTests.DebugPrint_ShowsTheTypeAndItsFields`, `FeatureTests.FieldType_DeclaredLater_IsFound`, `MixinTests.Self_BecomesTheNameOfTheType`. Suiten 307 + 136 grün.

## Primary Constructor (#207, aus [ROADMAP.md](./ROADMAP.md))

- [x] **Ein Primärkonstruktor wird hinter dem Typnamen geschrieben**, wie in C#: `class Person(name: string, age: i32) { }` und `struct Point(x: i32, y: i32) { }`. `ClassDeclarationParser` und `StructDeclarationParser` lasen das `(` bisher nur und ließen es stehen (`//todo: Parse Primary Ctor`); sie lesen jetzt die Parameterliste, die am Typ als `PrimaryParameters` hängt.
- [x] **Der Compiler erzeugt, was sonst von Hand geschrieben wird**: pro Parameter eine Property, deren Wert in einem privaten Feld (`<name>k__BackingField`, die Konvention von C#) liegt, und einen `.ctor`, der die Argumente der Reihenfolge nach dort ablegt. `PrimaryConstructorStage` hängt dafür einen `implement <Typ>`-Block an den Baum — der Weg, auf dem der Compiler Mitglieder eines Typs heute aufnimmt. Ein Parameter mit `mut` bekommt zusätzlich einen Setter: `class Counter(mut count: i32)`.
- [x] **Ein Parameter, der ein Feld des Typs nennt, ist ein Fehler.** Im Primärkonstruktor verdeckt der Parameter das Feld; der erzeugte Speicher hätte das Argument in sich selbst geschrieben. Das wird gemeldet statt emittiert (`primary-constructor-clash.scs`).
- [x] **Ein Typ ohne Rumpf endet mit `;`.** `class Person(name: string);` und `class Marker;` brauchen keine geschweiften Klammern; `ParseDeclarationMembers` las das Semikolon schon immer als leeren Rumpf, nur stand es nirgends und war ungeprüft. Ein Typ ganz ohne Abschluss meldet dagegen einen Fehler. `enum`, `union` und `unit` kennen die Form nicht.
- Offen: Ein eigener Konstruktor neben einem Primärkonstruktor wird nicht geprüft; C# verlangt dafür `: this(...)`, das es hier nicht gibt. Und ein Parameter ist nur über seine Property erreichbar, nicht als Feld in Methoden des Typs.
- Tests: `PrimaryConstructorTests` (6), `SourceLocationTests`, `ClassTests.Class_With_Primary_Constructor_Should_Pass`, `ClassTests.Struct_With_Primary_Constructor_Should_Pass`. Suiten 314 + 140 + 30 grün.

## Params-Parameter (#223, aus [ROADMAP.md](./ROADMAP.md))

- [x] **Ein Parameter sammelt die überzähligen Argumente.** `func first(...values: i32)` wird als `i32[]` deklariert; `first(7, 8, 9)` packt die drei Werte in ein Array, `first()` in ein leeres. Die Form `...i32` ohne Namen wird ebenfalls gelesen — der alte Plan wollte sie so, der Rumpf kann das Array dann aber nicht ansprechen. Ein `params`-Parameter, hinter dem noch einer steht, meldet „A params parameter has to be the last one".
- [x] **Der Parameter trägt `ParamArrayAttribute`.** Das ist die Laufzeitkonvention und beantwortet die offene Frage aus dem Plan: keine eigene Liste `ParamsFunctions`. Ein Aufruf erkennt den Parameter an den `ParamDef`s der Methode (`MethodDef.Params`).
- [x] **Die Kandidatensuche rechnet mit der offenen Anzahl.** `Utils.AcceptsArgumentCount` und `Utils.AcceptsArguments` ersetzen die feste Prüfung „ParamSig.Count == Argumente" an allen drei Aufrufstellen (freie Funktion, Member, Konstruktor); `ConvertArguments` packt danach und konvertiert jedes Argument auf seinen Typ.
- Grenze: **Array-Literale kompilierten hier noch nicht.** `[1, 2]` erzeugte `SyntaxTree.ArrayInstantiation`, einen Knoten, den `Utils.CreateValue` nicht kannte (`InitializerListExpression` → NotImplementedException). Das war älter als #223 und traf auch `let x = [1, 2];`. Deshalb baut der Aufruf sein Array im IR (`CreateNewArray` + `CreateArrayStore`); mit #258 kompilieren Array-Literale inzwischen regulär.
- Auch ein Aufruf aus einer anderen Kompilation packt die Argumente: die Suche über den Resolver („Freie Funktionen
  (#199)") liefert ein `MethodDef` der referenzierten Bibliothek, samt `ParamDef`s und `ParamArrayAttribute`.
  `ReferencedFunctionTests.LibraryFunction_PacksParamsArguments` prüft `sum(1, 2, 3)` über eine Assembly-Grenze.
- Tests: `ParamsTests` (5) prüfen Aufruf mit 0, 1 und 3 Argumenten, feste Parameter davor, die Deklaration (`Int32[]` + Attribut) und einen falschen Elementtyp; `FunctionTests` (3) die Syntax und die Stellung. Suiten 321 + 146 + 30 grün.

## `Deconstruct` als Mixin (#210) und `out`-Argumente (#222)

- [x] **`Deconstruct.scs` erzeugt `Deconstruct(out __X: i32, …)`.** `includes Deconstruct` gibt jedem Typ eine
  Methode, die die Werte seiner Felder in Deklarationsreihenfolge an Variablen des Aufrufers gibt — das Gegenstück
  zu C#s Destrukturierung. Der Rumpf ist `$fields { __$field = $field; }`: die rechte Seite ist das Feld der
  Instanz, nicht der Parameter.
- [x] **Die Namen tragen `__`.** Ein Parameter verdeckt ein gleichnamiges Feld im Rumpf; `out X` hätte mit `X = X`
  den Parameter in sich selbst geschrieben. Der Mixin behält die Präfixe bei, damit der Rumpf die Felder kurz nennen
  kann.
- [x] **Ein `$fields`-Marker steht jetzt auch in einer Parameterliste.** Vorher war die Mixin-Datei so nicht
  parsebar („Expected … TypeLiteral, but got StringLiteral"), weil der Parser `$fields` als Parameternamen las.
  `ParameterDeclarationParser.ParseList` überspringt einen `$`-Platzhalter mit seiner `( … )` und seinem `{ … }`,
  wie `TypeMemberParser` es an Mitgliedsposition schon tat; der Expander setzt die echte Signatur ein.
- [x] **`out`-Parameter an Mitgliedern und Schnittstellen.** `CollectImplementationsListener` und
  `CollectInterfacesListener` erzeugen sie als Zeiger mit `ParameterAttributes.Out`, wie es freie Funktionen schon
  taten.
- [x] **Ein `out`-Aufruf aus Socordia-Quelltext.** `Utils.AcceptsArguments` vergleicht den Wert mit dem Typ hinter
  dem Zeiger, und `Utils.ConvertParameter` gibt dem Aufruf `LoadInst.Address` — die Adresse der Variablen. Vorher
  scheiterte `setFive(k)` an „No matching overload of 'setFive'".
- Grenzen: Ein Ausdruck, der keine Variable ist, taugt nicht als `out`-Argument (die IR-Prüfung meldet es), und
  `Deconstruct` wird nur mit `includes` erzeugt, nicht automatisch; eine Zerlegungssyntax wie `let (x, y) = p;` gibt
  es nicht.
- Tests: `DeconstructMixinTests` (3) prüfen die Signatur (`Int32&` + `IsOut`), die Werte aus den Feldern der Instanz
  und dass zwei Instanzen ihre eigenen Werte liefern; `FunctionTests` (4) Syntax, Stellung und den Platzhalter in
  der Parameterliste. Suiten 324 + 147 + 30 grün.

## Freie Funktionen (#199, aus [ROADMAP.md](./ROADMAP.md))

- [x] **Geprüft und abgehakt.** Vierzehn Formen laufen gegen den echten Compiler und die emittierte Assembly: Aufruf
  mit und ohne Argumente, Ausdrucksrumpf, Überladungen, Vorwärtsaufruf, Rekursion, `out`-, `...`- und
  Standardparameter, `static`, verschachtelte Aufrufe und Verkettung.
- [x] **Ein Standardwert wird an der Aufrufstelle eingesetzt.** `i32 = 100` wurde geparst und am `ParamDef`
  gespeichert, aber der Aufruf verlangte trotzdem alle Argumente (`withDefault(5)` → „No matching overload"). Neu:
  `Utils.IsRequiredParameter`, `RequiredCount` und `DefaultValueOf` zählen und füllen die fehlenden Argumente in
  `ConvertArguments`; fehlt ein Pflichtparameter, bleibt es ein Fehler.
- [x] **Freie Funktionen einer referenzierten Bibliothek sind aufrufbar.** Sie stehen im Typ `Globals` des
  Namespaces, in den die Bibliothek kompiliert wurde (`--root-namespace Lib` → Assembly `Lib`, Typ `Lib.Globals`).
  Referenzierte Typen liegen nicht in `Module.TypeDefs`; `CallExpressionListener` fragt darum für jeden Namespace
  aus `Utils.ReferenceNamespaces` den Resolver (`<ns>.Globals`). Die eigene `Globals` wird zuerst gefragt, damit
  eine Funktion des Programms eine gleichnamige der Bibliothek verdeckt.
- Grenze: Der Compiler liest `import Lib;` nicht aus — der Namespace der Bibliothek muss als
  `--reference-namespace Lib` übergeben werden, sonst bleibt es bei „Function … not found"
  (`ReferencedFunctionTests.LibraryFunction_WithoutReferenceNamespace_IsNotFound`). Die LSP-Seite kennt den Import
  aus dem Quelldokument und ist davon nicht betroffen.
- Grenze: Jede Kompilation heißt `Socordia.Output`, solange kein `--root-namespace` gesetzt ist. Zwei Ausgaben
  desselben Namens können einander zur Laufzeit nicht auflösen, eine Bibliothek braucht also einen eigenen
  Root-Namespace.
- Tests: `ReferencedFunctionTests` (6) für Aufruf, Standardwert, `...`, `out` und Verdeckung über eine
  Assembly-Grenze; `FeatureTests.DefaultArgument_IsAppliedAtTheCallSite` und
  `FeatureTests.RequiredParameter_ThatIsMissing_IsRejected` innerhalb einer Kompilation. Suiten 333 + 147 + 30 grün.

## Modul-Initializer per Attribute (#219, aus [ROADMAP.md](./ROADMAP.md))

- **Auslöser:** `@ModuleInitializer` über einer freien Funktion. Der Compiler sammelt die Funktionen und ruft sie aus
  dem Typinitialisierer des Modultyps `<Module>` auf, in der Reihenfolge der Deklaration. Die Laufzeit führt ihn
  genau einmal aus, und zwar vor jedem anderen Code des Moduls (ECMA-335-Augment „Module Initializer": der
  Typinitialisierer von `<Module>`).
- **Markierung:** Die annotierte Funktion bekommt `System.Runtime.CompilerServices.ModuleInitializerAttribute`
  (`Extensions.AddModuleInitializerAttribute`), der erzeugte `.cctor` `CompilerGeneratedAttribute` — dieselbe Form,
  die der C#-Compiler erzeugt. Am C#-Ergebnis nachgemessen: genau **eine** Methode `<Module>..cctor`
  (`Private, Static, SpecialName, RTSpecialName`), keine Klasse `<Module>` mit eigenem statischen Konstruktor, und
  die Aufrufe stehen in Quelltextreihenfolge.
- **Prüfungen** in `CollectFunctionsListener.RegisterModuleInitializer`: freie Funktion, keine Parameter, kein
  Rückgabewert (`: none` oder ohne Rückgabetyp), kein `extern`. Eine Attribute an einer anderen Deklaration (Klasse,
  Struktur, Mixin …) meldet `` `@ModuleInitializer` belongs on a free function. `` statt still ignoriert zu werden.
- **Zwei Fehler, die den Weg dahin blockierten:**
  - `Utils.EmitAttribute` las `attribute.Name.Children.Last`. Ein einfacher Name (`@Serializable`) hält seinen Text
    aber in einer Property und hat keine Kinder — jede einfache Attribute brach mit „Compilation failed: Children is
    empty" ab. Jetzt wird der letzte Namensbestandteil über `Attribute.LastNameSegment` bestimmt, und
    `Attribute.SimpleName`/`Attribute.Is(name)` liefern die Prüfung für Compiler und LSP aus einer Stelle.
  - Fehler an `Attribute`-Knoten erreichten die Meldungsliste nie: Attributeen hängen in den `Properties` ihrer
    Deklaration, nicht in `Children`, und `PrintErrorsStage` sammelt nur `ThisAndDescendentsWithErrors`. Gemeldet wird
    deshalb an der Deklaration.
- **Cilica:** Der Typ `<Module>` existiert in jedem Modul bereits (der Writer verlangt ihn: `FindType(null,
  "<Module>")`, sonst „Module is missing its global type"). Angelegt wird keine zweite Kopie — ein selbst erzeugter
  Typ dieses Namens landet als zweiter `<Module>` in der Assembly und macht die Metadaten ungültig.
- **LSP:** Der Missing-Doc-Comment-Analyzer (SOC007) übergeht eine Funktion mit `@ModuleInitializer`; sie wird von der
  Laufzeit aufgerufen und ist kein Teil der Schnittstelle des Moduls.
- **Grenzen:** Ein Mitglied eines Typs geht nicht — solche Funktionen kompilieren derzeit ohnehin nicht
  (`parameterCount`). Ein falsch geschriebener Attributesname endet weiterhin in „Compilation failed: cannot get type
  … from node": `Utils.GetTypeFromNode` wirft, statt `null` zu liefern (vorbestehend).
- **Tests:** `ModuleInitializerTests` (3) — der Initializer läuft vor `main` und in Deklarationsreihenfolge (Ende-zu-Ende
  über eine geladene Assembly), ein Parameter und ein Rückgabewert werden abgelehnt; `MissingDocCommentTests.
  ModuleInitializer_IsNotReported`. Suiten 383 + 159 + 120 grün.
- **Doku:** `learn/extended/module-initializers.md` (neu, in `learn/SUMMARY.md` eingetragen).
## Union of existing types (#201, aus [ROADMAP.md](./ROADMAP.md))

- **Neue Form:** `union Shape(Circle, Square);` — die Union fasst bestehende Typen zusammen und erzeugt keine
  Untertypen mehr. Die alte Form `type Shape = | Circle(radius: i32) | Square(side: i32);` ist entfernt, samt AST
  (`DiscriminatedUnionDeclaration`, `DiscriminatedType`), Parser und `CollectDUsListener`.
- **Ausgabe wie in der C#-Spezifikation** (`csharplang`, `proposals/csharp-15.0/unions.md`, Abschnitt „Lowering"):
  ein `sealed` Struct mit `SequentialLayout`, `[Union]` und `[CompilerGenerated]`, einem Konstruktor je Falltyp,
  `get_Value` und `ToString`/`GetHashCode`, die an den Inhalt durchreichen. Ein Werttyp unter den Falltypen wird beim
  Eintritt geboxt (`IRBuilder.CreateBox`), weil der Inhalt als eine Objektreferenz liegt.
- **Grenze:** `Value` ist als `get_Value` ausgegeben, nicht als Property-Metadaten — Socordia schreibt für
  Properties nur `get_X`/`set_X` (`TypeDef.Properties` wird nirgends benutzt). Ein C#-Konsument sieht daher eine
  Methode. Ebenso fehlt `Equals` und die Union-Konvertierung/-Musterprüfung; eine mit `default` erzeugte Union hat
  keinen Inhalt, und `ToString`/`GetHashCode` reichen an diesen fehlenden Inhalt durch.
- **Nebenbefund:** `GetTypeFromNode` konnte `object` nicht auflösen, weil Socordia den Typ `obj` nennt; das Fixture
  schreibt deshalb `obj`. Eine Zuordnung `object` → `System.Object` wurde bewusst **nicht** eingebaut, `obj` bleibt
  der einzige Name.
- **Tests:** `UnionTests` (5) prüft Struct-Form, `[Union]`, einen Konstruktor je Falltyp, `get_Value` und dass
  `Circle`/`Square` unverändert bleiben. Fixture `Fixtures/Features/unions.scs`; `Fixtures/Features/union.scs` jetzt
  `union Content(string, obj);`. Suiten 386 + 159 + 120 grün.
- **LSP:** die vier Stellen, die `DiscriminatedUnionDeclaration` nannten, sind bereinigt; `MissingDocCommentTests`
  erwartet für `union` die Meldung `Union 'Shape'`.
- **Doku:** `learn/extended/unions.md` neu geschrieben.

## Memory Unions (`union Name { ... }`)

- **Verhalten:** `public union Color { let value: u32 = 0; let mut R: u8 = 0; }` deklariert eine C-artige Union mit
  überlappenden Feldern. Die Zahl nach `=` ist der `FieldOffset` (nicht der Initialwert); fehlt sie, ist der Offset
  `0`. Felder mit gleichem Offset teilen sich Speicher, verschiedene Offsets liegen getrennt im selben Struct. Der
  Compiler emittiert einen Werttyp mit `TypeAttributes.ExplicitLayout` und je Feld `CreateField(..., layoutOffset)`;
  die Laufzeit sieht `LayoutKind.Explicit` und die entsprechenden `Marshal.OffsetOf`-Werte. Wie bei Structs entstehen
  ein parameterloser Konstruktor (`Color::new()`) und ein Feld-Konstruktor (`Color::new(value, R)`); es gibt bewusst
  kein `[Union]`-Attribut und keinen `Value`-Accessor der Typ-Union.
- **Umsetzung:** `UnionDeclarationParser` erkennt neben `union Name(T1, T2);` die Brace-Form und liest die Mitglieder
  über `ParsingHelpers.ParseDeclarationMembers`; `UnionDeclaration` trägt `IsMemoryUnion` und `Members`.
  `CollectUnionsListener.EmitMemoryUnion` legt den Typ mit `Sealed | ExplicitLayout` und `ValueType`-Basis an,
  erzeugt die Felder mit Offset aus dem Literal (nicht-negative Ganzzahl, sonst Fehler) und ruft
  `CommonIR.GenerateCtor`/`GenerateEmptyCtor`. Nur Felder sind in einem Memory-Union-Rumpf erlaubt; Offsets müssen
  ganzzahlige Literale sein.
- **Tests:** `MemoryUnionTests` (3 Tests) mit Fixture `Fixtures/Features/memory-union.scs`: prüft `LayoutKind.Explicit`,
  `Marshal.OffsetOf`, `Marshal.SizeOf`, überlappende Felder (`Whole`/`Part`) und getrennte Offsets (`Sprite`).

## Präfix-Automatik für Unit-Namen (#230, aus [ROADMAP.md](./ROADMAP.md))

- **Name:** `kW`, `cm`, `mg`, `GHz` funktionieren ohne eigene Deklaration. Ein Unit-Name, der keinem deklarierten Typ
  entspricht, wird in Präfix und Rest-Unit zerlegt; der Compiler baut den Typ und beide Konvertierungsregeln.
- **Freischaltung:** `unit_group power of f64 { W; } prefixed`. `prefixed` ist ein kontextuelles Wort nach der
  Mitgliederliste (`UnitGroupDeclaration.Prefixed`, `UnitGroupDeclarationParser`), kein reserviertes Schlüsselwort.
  Ohne die Markierung bleibt jeder Name unverändert; ein Präfix greift also nur in einer Familie.
- **Präfixe und Typnamen:** `k` Kilo, `M` Mega, `G` Giga, `T` Tera, `m` Milli, `c` Centi, `d` Deci, `n` Nano
  (`UnitPrefixes.All`). Der Typ heißt ausgeschrieben `<Präfix><Unit>`, also `KiloWatt`, `CentiMetre`, `MilliWatt`; die
  Unit-Wörter stehen in `UnitPrefixes.Words`. Deshalb bleiben `mW`/`MW` und `mN`/`MN` getrennt, was mit
  `ToPascalCase` auf dem Rohstring nicht möglich war.
- **Vor-Durchgang:** `CollectUnitGroupsStage` sammelt die Unit-Gruppen und die Unit-Namen vor `CollectTypesStage`
  (Literal über `UnitLiteral.WrittenUnit`, Typ über `UnitTypeName.WrittenUnit`), zerlegt sie, legt die Typen mit
  `UnitTypeFactory` an und meldet zwei Familien, die denselben Typ bauen würden, mit Position. Die Regeln folgen in
  `EmitPrefixedUnitConversionsStage` nach dem Einsammeln der deklarierten Typen und vor jeder Body-Kompilierung.
- **Regeln:** eine synthetisierte Unit konvertiert gegen ihre Rest-Unit (`kW ↔ W`, Faktor 1000) und erreicht die Basis
  transitiv; `1<kWh>` in `J` sind 3 600 000 J über `kWh → Wh → J`
  (`DefaultImportTests.BasePrefixedUnit_IsUsableAndConverts`).
- **Auflösung:** `Utils.GetTypeFromNode` (beide Varianten) und `Utils.CreateUnitLiteral` suchen den geschriebenen Namen
  zuerst, dann die synthetische Form; die Regelsuche (`Utils.TryConvertUnit`) bildet aus den `Globals` des Moduls und
  der Referenzen einen Graphen, damit die lokale Präfix-Unit die Regeln der Bibliothek erreicht.
- **Bibliothek:** `SI.scs`, `Length.scs`, `Mass.scs`, `Time.scs`, `Volume.scs` und `Data.scs` tragen `prefixed`; die
  handgeschriebenen Präfix-Einheiten und ihre Regeln (`mA`, `kA`, `mK`, `mmol`, `kHz`, `MHz`, `GHz`, `kN`, `kJ`, `MJ`,
  `kW`, `MW`, `kPa`, `MPa`, `mV`, `kV`, `kohm`, `Mohm`, `mC`, `nA`, `mg`, `ms`, `ml`, `cl`, `dl`, `kB`, `MB`, `GB`,
  `TB`, `milliwatt`, `millinewton`, `meganewton`, `GW`, `GJ`, `kWh`, `kcal`, `mbar`, `nV`, `milliohm`, `mAh`) sind
  gelöscht. `Length.scs` besteht nur noch aus `m`, `inch`, `ft`, `yd`, `mi`, `nmi`, `AU`, `ly`, `pc`. `hPa`, `hl`
  bleiben deklariert (`h` ist kein Präfix), und `Area.scs` bekommt eine Gruppe **ohne** `prefixed`: ein Präfix auf
  `m²` skaliert das Quadrat, nicht die Seite.
- **`kWh` (offene Kante, entschieden):** Die Energie-Familie hat zwei Ebenen, `J` als Basis und `Wh`/`cal` als
  Mitglieder mit eigener Präfix-Erlaubnis. Ihre Regeln `Wh ↔ J`, `cal ↔ J` bleiben von Hand, die Automatik ergänzt
  `kWh ↔ Wh`. Dasselbe Muster trägt `mAh` (`C` Basis, `Ah` Mitglied).
- **Grenzen:** Ein Präfix auf eine Kubik-Einheit skaliert den Kubus (`NanoM3` = 10⁻⁹ m³, nicht (nm)³); die
  konventionellen Kubik-Einheiten bleiben deshalb deklariert. `t`/`T`, `s`/`S`, `h`/`H` bleiben ausgeschrieben, weil sie
  keine Präfix-Fälle sind. Jede Kompilation, die eine Präfix-Unit benutzt, definiert sie selbst.
- **Tests:** `FeatureTests` (4) — ohne Deklaration, Faktor in beide Richtungen, deklarierte Unit gewinnt, Konflikt
  zweier Familien ist ein Fehler; `DefaultImportTests` (1) über die geladene Basisbibliothek; Fixtures
  `Fixtures/Features/unit-prefix.scs`, `Fixtures/Features/unit-prefix-declared.scs`,
  `Fixtures/Errors/unit-prefix-conflict.scs`; `TestProject1` (3) für `prefixed` und `UnitLiteral.WrittenUnit`. Suiten
  402 + 162 + 121 grün.
- **Doku:** `docs/adr/0004-prefixed-unit-names.md` (neu), `learn/the-basics/data-1/unit-types.md` (Abschnitt
  „Prefix units“).
## Zusammengesetzte Units aus einer Multiplikation (#231, aus [ROADMAP.md](./ROADMAP.md))

- **Verhalten:** `a * b` mit zwei Units ergibt die zusammengesetzte Unit. Gleiche Namen falten ihre Potenz: `m * m` ist
  `m²` (`M2`), `m² * m` ist `m³` (`M3`) — derselbe Typ, den `unit m²` und das Literal `12<m*m>` bezeichnen. Verschiedene
  Units bilden den `_Times_`-Namen (`m * s` ist `M_Times_S`) und werden nicht umgerechnet (`m * cm` ist `M_Times_Cm`).
  Der Rohwert der beiden Operanden wird multipliziert und in den neuen Typ verpackt.
- **Umsetzung:** `Utils.CreateBinaryValues` ruft für `*` mit zwei Unit-Operanden `CompositeUnitCollector.Compose`;
  `Utils.CreateUnitProduct` lädt beide `value__`, multipliziert sie und ruft den Konstruktor des Ziels. Der Name entsteht
  aus den *geschriebenen* Unit-Namen (`Name`-Feld des Typs), damit `m * kW` und `12<m*kW>` denselben Typ `M_Times_KW`
  ergeben.
- **Faltung:** `ParsingUtils.CompositeUnitName` faltet bei einer reinen `*`-Kette die Potenzen gleicher Units und gilt
  damit auch für die geschriebene Form (`unit m*m`, `12<m*m>`). `CompositeUnitCollector` erkennt einen zusammengesetzten
  Namen an den Operatoren der *geschriebenen* Form (`UnitLiteral.WrittenUnit`, `UnitTypeName.WrittenUnit`), weil `m*m`
  und `m²` denselben kanonischen Namen `M2` tragen.
- **Wiederverwendung:** `Compose` sucht den Namen im Modul **und in den Referenzen**. `2<cm> * 2<cm>` ergibt daher die
  in der Bibliothek deklarierte `cm²` samt ihrer Regel: `DefaultImportTests.BaseSquare_FromAProduct_IsTheDeclaredSquare`
  rechnet `4 cm² = 0.0004 m²`.
- **Reihenfolge:** Fehlt der Typ, legt der Körper ihn beim Kompilieren an. Das ist deterministisch, weil der Name allein
  aus den beiden Operanden folgt und der nächste Aufruf ihn über `FindType` findet.
- **Offen:** Die **Division** zweier Units (`a / b`) bildet weiterhin keinen `_Per_`-Typ; der Parser kennt die
  Schreibweise (`km/h`), die Semantik (Kürzen, Umrechnen) ist nicht entschieden. Ein Produkt ohne deklarierte Unit hat
  keine Regeln: `1<m*cm> + 1<cm²>` bleibt ein Fehler.
- **Tests:** `FeatureTests.MultiplyingTwoUnits_ComposesTheResultType` — 6 `M2`, 4 `M2`, `unit m*m` und `unit m²` als
  derselbe Typ, 10 `M_Times_S`; Fixture `Fixtures/Features/unit-multiply.scs`; der frühere Fehlerfall
  `Fixtures/Errors/unit-multiply-units.scs` und sein Test sind entfernt. Suiten 404 + 163 + 121 grün.
- **Doku:** `docs/adr/0005-composed-units.md` (neu), `learn/the-basics/data-1/unit-types.md` (Abschnitt „Composite
  units“).
## Pixel als Einheit und ein Marker für Units (#232, aus [ROADMAP.md](./ROADMAP.md))

- **Pixel `px`:** `Socordia.Base/Units/Pixel.scs` deklariert `unit px of f64;` in der Gruppe `pixel` (nicht `prefixed`,
  ein Präfix hat für ein Pixel keine Bedeutung). Es gibt bewusst **keine** Regel zu einer Länge: die Pixeldichte ist
  gerätespezifisch, ein Standardwert (96 dpi) wäre still falsch. Der Quelltext zeigt das Muster, wie ein Programm die
  Regel mit seiner eigenen Dichte schreibt (`rules for px { to cm … }`). `BasePixelUnit_HasNoLengthRule` belegt beides:
  `12<px>` ist nutzbar, `1<px> + 1<cm>` meldet „without a conversion rule".
- **`UnitAttribute` entfernt:** Der Marker in `Socordia.Runtime/CompilerService` war toter Code — nirgends benutzt und
  ohne Bezug zum Compiler. Vereinheitlicht auf `MeasureAttribute`, das `CollectUnitsListener` emittiert und
  `Utils.IsUnitType` prüft; `BasePixelUnit_IsMeasuredWithMeasureAttribute` hält das für `Px` fest. Der Kommentar in
  `Socordia.Base.scsproj` nennt nur noch `MeasureAttribute`.
- **Tests:** `DefaultImportTests` (2). Suiten 406 + 163 + 121 grün.
- **Doku:** `learn/the-basics/data-1/unit-types.md` (Absatz zu `px`).
## Unit-Gruppen als Typnamen in importierenden Modulen (#233, aus [ROADMAP.md](./ROADMAP.md))

- **Verhalten:** `let m: mass`, `func f(x: length): length` und `unit pixel` funktionieren in jedem Modul, das die
  Bibliothek referenziert — nicht mehr nur in dem Dokument, das die Gruppe deklariert.
- **Umsetzung:** `CollectUnitsListener` schreibt `@UnitGroup("<name>")` auf die Basiseinheit jeder Gruppe
  (`Socordia.Runtime/CompilerService/UnitGroupAttribute.cs`, neu). `Utils.FindUnitGroup` fällt bei einem Namen, der
  weder Typ noch Präfix-Unit ist, auf diese Attribute zurück: erst die Typen der eigenen Kompilation, dann die der
  Referenzen, gefiltert auf die sichtbaren Namensräume (`VisibleNamespaces`). `Utils.UnitGroupsOfReferences` liest die
  Referenz-Gruppen einmal pro Kompilation; `Utils.ForgetUnitGroups` verwirft sie in `Driver.Create`.
- **Vor-Durchgang:** `CollectPrefixedUnitsStage` heißt jetzt `CollectUnitGroupsStage` und merkt sich jede Gruppe mit
  ihrer Basiseinheit, bevor die Typen entstehen. Der lokale Alias in `UnitGroupAliasListener` bleibt für das
  deklarierende Dokument.
- **Grenzen:** `--no-default-imports` verbirgt die Gruppen wie die Einheiten. Zwei Gruppen mit demselben Namen in
  verschiedenen Modulen sind nicht unterschieden.
- **Tests:** `DefaultImportTests.BaseUnitGroupNames_AreUsableInAConsumer` (`mass`, `length`, `pixel` als Rückgabetypen
  der geladenen Assembly), `NoDefaultImports_HidesBaseUnitGroupNames`. Suiten 408 + 163 + 121 grün.
- **Doku:** `docs/adr/0006-unit-group-names-in-importing-modules.md` (neu).

## Embedded Resources im SDK

- **Verhalten:** Ein `.scsproj` nutzt `<EmbeddedResource Include="..." />` wie im C#-SDK. Der Manifest-Name ist
  `<RootNamespace>.<Pfad in Punktschreibweise>`, `<LogicalName>` überschreibt ihn. `.resx` wird standardmäßig über
  `**/*.resx` eingebunden, von `GenerateResource` zu `.resources` kompiliert und unter
  `<RootNamespace>.<Name>.resources` eingebettet; kulturspezifische Dateien landen in
  `<Kultur>/<Assembly>.resources.dll`. Der Compiler bettet `-r`/`--resource` unter dem Dateinamen ein. Gelesen wird
  über `Assembly.GetManifestResourceStream` bzw. `ResourceManager`.
- **Umsetzung:** `Socordia.CoreCompile.targets` definiert `CreateManifestResourceNames` wie die C#-Targets (über
  `CreateCSharpManifestResourceName`) und übergibt `@(_CoreCompileResourceInputs)` an den Task; `SocordiaBuildTask`
  verwendet `LogicalName` und fällt sonst auf den Dateinamen zurück; `Driver.Create` bettet die Ressourcen der
  Kommandozeile ein.
- **Tests:** `SdkProjectResourceTests.ProjectResources_AreNamedCompiledAndPlacedLikeTheCSharpSdk`,
  `EmbeddedResourceTests.CommandLineResource_IsEmbeddedAndReadableByTheProgram`,
  `BuildTaskTests.EmbeddedResource_WithLogicalName_IsStoredUnderThatName` und
  `BuildTaskTests.EmbeddedResource_WithoutLogicalName_UsesFileName`.

## Generische Typen auf der Aufrufseite

- **Verhalten:** `List<string>`, `Dictionary<string, i32>`, verschachtelte Argumente (`Dictionary<string, List<i32>>`)
  und vollqualifizierte Namen (`System.Collections.Generic.List<string>`) sind nutzbar. Die Definition wird mit
  Arity (`List`1`) aufgelöst, die Argumente werden aufgelöst und über `TypeDef.GetSpec(...)` zu einem `TypeSpec`
  instanziiert. Konstruktoren (`List<string>::new()`), Instanzmethoden, Properties, Indexer, Felder generischer
  Structs, Parameter, Rückgabetypen, Felder deklarierter Typen, `default(...)`, `typeof(...)`, Casts, Arrays von
  Generics sowie die Zuweisung an und die Implementierung von generischen Schnittstellen (`List<string>` →
  `IEnumerable<string>`, `class Point : System.IEquatable<Point>`) funktionieren; Aufrufe über die Schnittstelle
  dispatchen an die implementierende Methode.
- **Umsetzung:** `GenericTypeName` trägt Namensraum und Argumente und hängt die Argumente als Kinder an (für
  Import-/Kontextauflösung). `TypeNameParser` parst qualifizierte und verschachtelte Generics; `IdentifierParser`
  erkennt `Type<...>::`/`Type<...>[` in Ausdrücken. `Utils.ResolveGenericType` löst Definition und Argumente auf;
  `CallExpressionListener`, `Utils.Values`, `BinaryOperatorListener`, `DeconstructionListener`,
  `ImplicitTypeCastTable`, `CompileFunctionsStage` und `ImplementInterfacesStage` behandeln `TypeDefOrSpec` statt nur
  `TypeDef`.
- **Nebenbei behoben:** `DefaultLiteral` und `TypeOfExpression` hängen ihren Typnamen an den AST (Importauflösung),
  `typeof` emittiert seine `GetTypeFromHandle`-Instruktion, und die Modul-Typauflösung unterstützt Array-/Pointer-
  Typen.
- **Grenzen:** Generische Definitionen sind für Klassen, Structs, Interfaces, Funktionen, Methoden und Mixins möglich;
  generische Unions sind inzwischen umgesetzt (Enums sind bewusst nicht generisch). Generic methods/functions are described below.
- **Tests:** `GenericTypeTests` (10 Tests) mit Fixture `Fixtures/Features/generic-types.scs`.

## Generische Typauflösung ohne Typargumente (`List::new()`)

- **Verhalten:** `List::new()`, `Dictionary::new()`, `Box::new("text")` und `Pair::new("k", 7)` leiten die
  Typargumente ab. Der Zieltyp kommt aus der Variablendeklaration, dem Rückgabetyp oder einer Zuweisung an Variable,
  Feld oder Property; bei einem generischen Typ aus Socordia werden sie zusätzlich aus den Konstruktorparametern und
  Argumenttypen abgeleitet. Ohne Zieltyp und ohne Konstruktorargumente (`let list = List::new();`) meldet der Compiler,
  dass die Typargumente nicht abgeleitet werden können.
- **Umsetzung:** `Utils.ResolveUnboundGenericType` findet die generische Definition über
  `FindGenericTypeDefinitions` (Arity-Namen `List`1` bis `List`16`), nutzt einen passenden erwarteten `TypeSpec` oder
  vereinheitlicht die Konstruktorparameter (`Unify`) mit den Argumenttypen. `CallExpressionListener` erhält den
  erwarteten Typ über `CreateValue`/`CreateCall`, `CreateBinary` reicht ihn durch `::` weiter und
  `BinaryOperatorListener` übergibt ihn bei Zuweisungen an Variable, Feld und Property.
- **Grenzen:** Ein Funktions- oder Methodenargument wird als Zieltyp für `List::new()` verwendet, indem
  `CallExpressionListener` die erwarteten Parametertypen vor dem Kompilieren der Argumente bestimmt; die
  Empfänger-Art (`Utils.TypeOf`) wird ohne Seiteneffekte in einem eigenen temporären `IRBuilder` ermittelt.
- **Tests:** `GenericInferenceTests` (6 Tests) mit Fixture `Fixtures/Features/generic-inference.scs`.

## Generische Klassen und Structs

- **Verhalten:** `class Box<T>` und `struct Pair<T, U>` deklarieren Typparameter, die in Feldern, Parametern,
  Rückgabetypen, Methoden, Properties und Primary Constructors (`class Holder<T>(value: T)`) gelten. Verwendet werden
  sie explizit (`Box<string>::new("text")`), inferiert (`Box::new("text")`, `Pair::new("k", 7)`), verschachtelt
  (`AutoBox<AutoBox<string>>`) und mit generierten oder geschriebenen Konstruktoren; bei Structs bleibt der
  parameterlose Konstruktor erhalten (`Pair::new()` mit Zieltyp).
- **Umsetzung:** `ClassDeclaration`/`StructDeclaration` tragen `TypeParameters`, die Parser lesen `<T, U>` nach dem
  Namen. `CollectClassesListener`/`CollectStructsListener` legen die `TypeDef` mit `GenericParamType[]` und
  Arity-Namen (`Box`1`) an. `GetTypeFromNodeImpl` und die Body-Auflösung (Variablen, `default`, `typeof`, Casts)
  lösen Typparameter über den deklarierenden Typ auf; `CollectImplementationsListener` findet `implement Box` über die
  generische Definition. Methoden und generierte Konstruktoren nutzen `TypeDef.SelfType()` als `this`-Typ
  (`TypeSpec` mit eigenen Parametern), und Felder im Methodenrumpf werden über die `FieldSpec` des Self-Typs
  referenziert, damit Cilica MemberRef-Token statt FieldDef-Token in generische Methoden schreibt.
  `WrittenConstructorTargets` vergleicht Namen ohne Arity-Suffix.
- **Grenzen:** Enums sind bewusst nicht generisch. Generische Unions sind inzwischen umgesetzt (Proposal
  `1.0/generic-unions`, Tests `GenericUnionTests`). Generische
  Funktionen, Methoden und Mixins sowie generische Interface-Namen in Mixin-Templates sind inzwischen umgesetzt
  (siehe unten).
- **Tests:** `GenericDeclarationTests` (7 Tests) mit Fixture `Fixtures/Features/generic-declarations.scs`.

## Generische Constraints

- **Verhalten:** Generische Klassen, Structs und Interfaces können ihre Typparameter mit `where`-Klauseln einschränken:
  `where T : class`, `where T : struct`, `where T : new()`, `where T : unmanaged`, `where T : notnull`,
  `where T : default`, Basisklasse, Interface oder ein anderer Typparameter (`where T : U`), auch kombiniert und in
  mehreren Klauseln (`where T : class, IMarker, new() where U : struct`). `unmanaged` prüft die Felder des
  Typarguments; `notnull` wird als Nullable-Metadatum emittiert, `default` bleibt ohne Constraint-Metadaten.
  Typargumente werden sowohl explizit (`ValueBox<i32>`) als auch inferiert (`ReferenceBox::new("text")`) und
  verschachtelt geprüft; die Constraints eines äußeren Typparameters gelten für verschachtelte Verwendungen
  (`Outer<T> where T : IMarker` darf `TaggedBox<T>` enthalten). Ungültige Kombinationen (`class` mit `struct`,
  `struct` mit `new()`, `new()` nicht zuletzt), unbekannte Typparameter und unbekannte Constraint-Typen werden
  gemeldet.
- **Umsetzung:** `GenericConstraint`/`GenericConstraintClause` tragen die geparsten `where`-Klauseln;
  `ClassDeclarationParser.ParseGenericConstraints` liest sie für Klassen, Structs und Interfaces.
  `Utils.CreateGenericParameters` setzt die `GenericParameterAttributes` (`ReferenceTypeConstraint`,
  `NotNullableValueTypeConstraint`, `DefaultConstructorConstraint`; bei `struct`/`unmanaged` zusätzlich der
  `System.ValueType`-Constraint wie in C#), das `IsUnmanagedAttribute` für `unmanaged` und das `NullableAttribute`
  für `notnull`.
  `Utils.ApplyGenericConstraints` löst die Constraint-Typen nach dem Anlegen aller Typen auf; dabei werden
  Typparameter über den deklarierenden Typ und Imports über die Deklaration aufgelöst.
  `ImplementInterfacesStage.Prepare` hängt Basisklassen und Interfaces bereits im `CollectTypesStage` an, damit
  Constraint-Prüfungen Vererbung und Interface-Implementierungen von Typen derselben Kompilierung sehen.
  `Utils.ScheduleGenericConstraintCheck` sammelt Prüfungen, `ValidateGenericConstraintsStage` führt sie nach dem
  Anlegen aller Felder, Methoden und generierten Konstruktoren aus (wichtig für `new()`), und
  `TypeArgumentsSatisfyConstraints` prüft Flags und Constraint-Typen rekursiv einschließlich generischer
  Typparameter-Constraints und der `unmanaged`-Feldprüfung.
- **Grenzen:** Constraints an generischen Funktionen und Methoden werden ebenso angewendet und geprüft. `notnull`
  prüft noch keine nullable Referenztypen (die Sprache kennt sie noch nicht; siehe ROADMAP als geplanter Punkt).
  Selbstreferenzielle Constraints wie `where T : System.IComparable<T>` ersetzen die eigenen Typparameter im
  Constraint und prüfen bei primitiven Argumenten die Interfaces des Laufzeittyps (`i32` implementiert
  `System.IComparable<System.Int32>`).
- **Tests:** `GenericConstraintTests` (12 Tests) mit Fixture `Fixtures/Features/generic-constraints.scs`.

## Generische Interfaces

- **Verhalten:** `interface IBox<T>` und `interface IPair<T, U>` deklarieren Typparameter, die in den
  Member-Signaturen gelten. Implementierende Typen nennen konkrete Typargumente
  (`class StringBox : IBox<string>`), geben eigene Typparameter weiter (`class TypedBox<T> : IBox<T>`) oder tragen
  zusätzlich Constraints (`class BoundedBox<T> : IBox<T> where T : class`). Interfaces können andere Interfaces
  erben (`interface IStringReadable : IReadable<string>`, auch generisch); geerbte Mitglieder sind über die
  abgeleitete Schnittstelle erreichbar und werden rekursiv als implementiert markiert. Aufrufe über eine Variable
  vom Schnittstellentyp (`IBox<i32>`) dispatchen an die Methode des implementierenden Typs.
- **Umsetzung:** `InterfaceDeclaration` und `InterfaceDeclarationParser` tragen `TypeParameters` und
  `GenericConstraints`; `CollectInterfacesListener` legt die `TypeDef` mit Arity-Namen (`IBox`1`) und
  `GenericParamType[]` an und verwendet `Utils.SelfType(type)` als `self`-Empfänger der Member-Signaturen.
  `ImplementInterfacesStage.Prepare` löst Schnittstellen- und Basisklassennamen über `Utils.ResolveGenericType` zu
  `TypeSpec` auf und trennt Interfaces von der einen Basisklasse anhand von `IsInterface`; `ImplementInterfacesStage`
  markiert implementierende Methoden rekursiv für geerbte Verträge. `GenericTypeName.ToString()` behält Namespace und
  Typargumente, `MixinExpander` ersetzt `SELF` in `implements`-Listen der Mixin-Rümpfe, und die Standardmixins
  `Equality`/`Comparable` implementieren `System.IEquatable<SELF>`/`System.IComparable<SELF>`.
- **Grenzen:** Generische Unions sind umgesetzt; Enums sind bewusst nicht generisch. Mixin-Templates transportieren
  generische Interface-Namen und eigene Typparameter auf `mixin` inzwischen vollständig (siehe unten).
- **Tests:** `GenericInterfaceTests` (2 Tests), `StandardMixinTests` (Interface-Mapping) mit Fixture
  `Fixtures/Features/generic-interfaces.scs`.

## Generische Funktionen, Methoden und BCL-Aufrufe (A und B)

- **Verhalten:** Funktionen und Methoden deklarieren Typparameter nach ihrem Namen und `where`-Klauseln nach dem
  Rückgabetyp (`func Identity<T>(value: T) -> T where T : IMarker`). Aufrufe nennen Typargumente explizit
  (`identity<i32>(7)`, `System.HashCode::Combine<i32, i32>(1, 2)`) oder leiten sie aus den Argumenttypen ab
  (`identity(8)`, `System.HashCode::Combine(1, 2)`); generische Methoden von .NET-Typen wie
  `System.HashCode.Combine<T1,T2>` und `System.Array.Empty<T>` werden über `MethodDesc.GetSpec` spezialisiert. Auch
  generische Methoden in `implement`-Blöcken und direkt im Klassen-/Struct-Rumpf funktionieren; Typparameter gelten in
  Signaturen, lokalen Typangaben, `default(T)`, `typeof(T)`, Casts und geschachtelten Aufrufen.
- **Umsetzung:** `Signature`/`SignatureParser` tragen `TypeParameters` und `GenericConstraints`;
  `Utils.CreateGenericParameters` erzeugt `GenericParamType` mit `isMethodParam: true`, `CreateMethod` erhält sie,
  und `Utils.ApplyMethodGenericConstraints` setzt Constraint-Typen samt `where T : IMarker`/Selbstreferenzen.
  `Utils.GetTypeFromNode` löst Methoden-Typparameter über `Mappings.Functions` und den AST-Vorfahren auf (mit
  `MethodGenericParamsOf`); `CallExpression` trägt `TypeArguments`, `IdentifierParser` erkennt `name<T>(...)`,
  `TypeNameParser.ParseGenericArguments` liest die Liste. `CallExpressionListener` spezialisiert explizit oder
  inferiert per `TryUnify` (inkl. `TypeSpec`/Arrays), prüft `MethodTypeArgumentsSatisfyConstraints` und verwendet
  `MethodDesc.GetSpec`; `MethodTypeParameters` filtert die Methoden-Typparameter von `MethodDesc.GenericParams`.
- **Tests:** `GenericFunctionTests` (4 Tests, Fixture `Features/generic-functions.scs`) und `GenericBclMethodTests`
  (3 Tests, Fixture `Features/generic-bcl-methods.scs`).

## Generische Mixins (G)

- **Verhalten:** `mixin Producer<T> for class` deklariert Typparameter, die in `implement SELF`-Blöcken, Feldern,
  Requirements und Interfaces als normale Typnamen (`T`) verwendet werden. Ein Ziel include't den Mixin mit
  Typargumenten (`class IntProducer includes Producer<i32>`, auch mehrere oder komplexe wie
  `Producer<System.Collections.Generic.List<string>>`); die Typargumente werden im generierten Code, in
  Interface-Listen und Requirements ersetzt. Fehlende oder überzählige Typargumente werden gemeldet.
- **Umsetzung:** `MixinDeclaration` trägt `TypeParameters`; `MixinDeclarationParser` liest `<T, U>` nach dem Namen.
  `MixinReference` trägt `TypeArguments`, `MixinReferenceParser` liest `<...>` nach dem Mixin-Namen.
  `MixinFragmenter` erkennt Typparameter als ganze Bezeichner und erzeugt `TemplateArgument`-Fragmente (analog zu
  `$parameter`), `MixinTemplateModel`/Renderer/Writer/Reader und das Laufzeit-`MixinTemplate` transportieren die
  Typparameter auch in referenzierten Bibliotheken. `MixinExpander.ApplySource` bindet die Typargumente und
  substituiert sie in Requirements/Implementations; `RenderDeclaration` schreibt die ersetzten Texte.
- **`where`-Constraints:** `mixin Tagged<T> for class where T : IMarker` deklariert Constraints wie eine generische
  Klasse (`class`, `struct`, `unmanaged`, `notnull`, `default`, `new()`, Basisklasse, Interface, anderer Typparameter,
  mehrere Klauseln). `MixinDeclaration` trägt `GenericConstraints`, gelesen nach `includes`; `MixinTemplateModel`,
  Renderer, Writer, Reader und das Laufzeit-`MixinTemplate` transportieren sie als Text, sodass eine Bibliothek ihre
  `where`-Klauseln mitbringt. `MixinExpander` prüft die Klauseln syntaktisch (Widersprüche, unbekannter Parameter,
  `new()`-Reihenfolge, auch ohne Include) und sammelt jede direkte Anwendung (`MixinApplication`).
  `ValidateMixinConstraintsStage` läuft direkt nach `CollectTypesStage` (vor `ImplementInterfacesStage`, solange
  `Mappings.Types` gefüllt ist), löst Typargumente und Constraint-Typen über die vorhandenen
  Generic-Constraint-Utilities auf (inklusive voneinander abhängiger Typparameter wie `where T : U`) und meldet
  Verstöße mit denselben Meldungen wie bei Klassen. Die Typargumente werden auch an die Constraints substituiert.
- **Tests:** `GenericMixinTests` (3 Tests, Fixture `Features/generic-mixins.scs`), `GenericMixinConstraintTests`
  (8 Tests, Fixture `Features/generic-mixin-constraints.scs`) sowie `MixinGraphLibraryTests` (Constraints und
  Anwendung über die Bibliotheksgrenze).
- **Grenzen:** `$properties` für `Serialize(ignore_fields: bool)` bleibt offen.

## Klassen-Vererbung, Mitglieder im Rumpf und Doku-Syntax

- **Vererbung:** Eine `class` listet ihre Basisklasse und Interfaces wie in C# hinter `:` auf (z. B.
  `class StringBox : BaseBox<string>, IBox<string>`); `extends` und `implements` sind keine Schlüsselwörter mehr.
  Basisklassen können generisch sein. Felder und Methoden der Basisklasse werden über `TypeSpec`-Substitution
  gefunden (`Utils.InstanceMethods`, `FindFieldInHierarchy`, `InstanceFieldsOf`), und generierte wie geschriebene
  Konstruktoren rufen den passenden Basiskonstruktor zuerst auf (`CommonIR`, `CompileFunctionsStage`).
- **Mitglieder im Klassen-/Struct-Rumpf:** `func`, `prop`, Indexer und Konstruktoren direkt im `class`-/`struct`-Rumpf
  werden über `CollectTypeMembersListener` an den Typ gehängt (`CollectImplementationsListener.EmitMembers` ist
  gemeinsam mit `implement`-Blöcken); `CollectFunctionsListener` sammelt sie nicht mehr als globale Funktionen.
- **Tests:** `ClassInheritanceTests` (3 Tests, Fixture `Features/class-inheritance.scs`) und
  `TypeBodyMemberTests` (2 Tests, Fixture `Features/type-body-members.scs`); Interface-Vererbung in
  `GenericInterfaceTests`.

## Entry Point und OutputType

- **Verhalten:** Ein Projekt, das nicht als Library gebaut wird (`OutputType` ungleich `Library`, CLI-Default `Exe`),
  muss eine freie Funktion `main` deklarieren; sonst meldet der Compiler
  „Missing entry point: a project that is not a library must declare a free function 'main'.“ Eine Library
  (`.scsproj` mit `<OutputType>Library</OutputType>` bzw. MSBuild-Default, CLI `--output-type Library` oder
  `--library`) benötigt kein `main`. `main` muss eine freie Funktion sein; Methoden in Klassen, Structs, Interfaces
  oder `implement`-Blöcken zählen nicht. Die freie `main` wird als `Module.EntryPoint` gesetzt.
- **Umsetzung:** `DriverSettings.OutputType`/`IsLibrary`; `CollectFunctionsListener` prüft `RootBlock`, `IsStatic` und
  den Namen `main`; `ValidateEntryPointStage` prüft nach `CompileFunctionsStage`; `SocordiaBuildTask.OutputType` und
  `Socordia.CoreCompile.targets` reichen `$(OutputType)` durch.
- **Tests:** `EntryPointTests` (6 Tests), `BuildTaskTests.EmptySource_*`.

## memoize mit generischen Typen, Mixin-Templates und globale Initializer

- **memoize:** `MacroExpander.ExpandMemoize` akzeptiert beliebige Typnamen (auch `List<string>`, `Dictionary<…>`)
  und schreibt den Cache als `Dictionary<{key}, {value}>`. Die Makro-Expansion erhält die Reihenfolge der ersetzten
  Kinder korrekt (`ExpandChildren`), und nicht-literale globale Initializer werden in `CompileFunctionsStage` nach dem
  Anlegen der Methoden in einem `.cctor` kompiliert; uninitialisierte Globals (`EmptyNode`) bleiben außen vor.
- **Tests:** `MemoizeTests` mit Fixture `Features/memoize-generic.scs`.

## SDK-Phasen und Teile von Phase 27 und 30

- **SDK-Release und Self-Hosting (Phase 14 und der offene Punkt „Paket-Build der Basisbibliothek“ aus Phase 7):**
  `src/Directory.Build.props` schaltet GitVersion für das Projekt `Socordia.Sdk` ab, damit dessen eigene Version
  `0.2.1` gilt. `Socordia.Sdk.csproj` packt den Ordner `Core` mit der Schreibweise, die `Sdk.targets` importiert
  (`..\Core\...`). `Socordia.Base.scsproj` referenziert `Socordia.Sdk/0.2.1` und den Runtime-HintPath dazu.
  `.github/workflows/sdk-release.yml` packt das SDK, legt es als lokalen NuGet-Feed an, baut `Socordia.Base` mit
  dem neuen Paket (Self-Hosting-Roundtrip) und veröffentlicht das Paket, wenn `NUGET_API_KEY` gesetzt ist. Lokal
  geprüft: `dotnet pack` erzeugt `Socordia.Sdk.0.2.1.nupkg` mit `Tasks/bin/Socordia.Build.Tasks.dll`; der Feed-Build
  von `Socordia.Base` endet mit 0 Fehlern.
- **CI (Phase 15):** `tests.yml` und `release.yml` installieren `11.0.x` (das Projekt zielt auf `net11.0`);
  Release-Artefakte heißen `Socordia-$tag-$target`, die Veröffentlichung sucht `Socordia*`. Offen bleibt der
  NuGet-Upload im Tag-Release von `release.yml` (er lud nur Artefakte hoch; das SDK-Paket veröffentlicht jetzt
  `sdk-release.yml`).
- **Templates (Phase 16):** Console-Template auf `net11.0`, Quelldatei `program.scs` statt `program.sc`;
  `template.json` nutzt `sourceName: ConsoleApp1` statt `Socordia`, weil sonst auch `Socordia.Sdk` in
  `<projectname>.Sdk` umbenannt wurde. Console-, Library- und Analyzer-Template pinnen `Socordia.Sdk/0.2.1`.
  `src/README.md` beschreibt `dotnet new install Socordia.Templates`, `dotnet new console -lang Socordia` und
  `dotnet new library -lang Socordia`. Neue Dateivorlage `socordia-editorconfig` liefert eine `.editorconfig` mit
  Formatierungs-, Benennungs- und Diagnoseschweregrad-Vorgaben; die drei Projekt-Templates enthalten sie.
  Template-Paket gepackt und in einer eigenen Hive installiert: die vier Vorlagen werden gelistet, `dotnet new
  socordia-analyzer -n MyAnalyzer` und `dotnet new console -lang Socordia -n MyApp` erzeugen Projekte mit
  `Socordia.Sdk/0.2.1` und `.scs`-Quellen.
- **Analyzer-Vorlage in Socordia und `IsAnalyzer` (Teile von Phase 27):** Das Template `socordia-analyzer` besteht
  aus `Analyzer1.scsproj`, `Analyzer1Analyzer.scs` und `Analyzer1CodeFix.scs` (Beispielregel `SOC900`: fehlender
  Zeilenumbruch, mit Code-Fix). Die Property `IsAnalyzer` (Default `false` in `Socordia.CoreCompile.props`) fügt in
  `Socordia.CoreCompile.targets` automatisch `<None Include="$(TargetPath)" Pack="true"
  PackagePath="analyzers/socordia/"/>` hinzu. Das erzeugte Paket enthält `analyzers/socordia/Analyzer1.dll`; der
  Compiler meldet mit `--analyzer` die Regel `SOC900`. Vertrag, Paketkonvention und `.editorconfig`-Schweregrade
  stehen in `docs/analyzers.md` und sind in `docs/README.md` verlinkt. Die Vorlage zeigt Grenzen der Sprache:
  optionale C#-Konstruktorparameter werden nicht ergänzt (`default(Nullable<ConfiguredSeverity>)`), Enum-Werte über
  `System.Enum::Parse<T>("…")`, und `text.EndsWith("\n")` stürzte zur Laufzeit ab (stattdessen `Substring`).
- **Compiler (Behebung für Referenzen und Vorlagen):** `ImplementInterfacesStage.Prepare` löst Schnittstellennamen
  über den Deklarationsknoten auf, damit `import` aus der Datei greift (vorher waren die Namen als Property-Liste
  nicht Teil des AST-Pfads), und behält das `Void`-Platzhalter-Ergebnis von `GetTypeFromNode` nicht mehr als
  Basisklasse (vorher Cast-Ausnahme). Test:
  `InterfaceImportTests.InterfaceOfReferencedLibrary_IsFoundThroughImport` (ohne `--reference-namespace`).
  `SocordiaBuildTask` filtert Targeting-Pack-Referenzen (`packs/Microsoft.NETCore.App.Ref`,
  `Microsoft.WindowsDesktop.App.Ref`, `Microsoft.AspNetCore.App.Ref`) aus dem Laden in den `ModuleResolver`; ihr
  Laden ließ Cilica Attribute mit Enum-Argument (`MixinAttribute`) mit `NotSupportedException` abbrechen. Grenze:
  Wer eine solche Referenz-Assembly per CLI-`--reference` lädt, trifft die Cilica-Grenze weiterhin.
- **Collection-/Iterator-Mixins (Teil von Phase 30):** `Socordia.Base/Mixins/Collections.scs` bringt
  `Collection<T>(items)` (`Count`, `IsEmpty`, `At`, `Put`, `First`, `Last`),
  `Socordia.Base/Mixins/Iterator.scs` bringt `Iterator<T>(items)` (Cursor-Feld `__cursor`, Konstruktor
  `new(values: T[])`, `Reset`, `HasNext`, `Next`). Beide arbeiten auf einem Array-Feld, dessen Name als
  Compile-Time-Argument übergeben wird; der Zugriff läuft über einen lokalen Alias, weil `$items[index]` im
  Mixin-Quelltext nicht geparst wurde. Tests: `CollectionMixinTests` (6 Tests) mit Fixture
  `Fixtures/Mixins/collection-mixins.scs`; die Sprachdoku `learn/src/mixins.md` beschreibt beide. Offen bleiben
  JSON, Datei-I/O und Assertions der Stufe.

## Code-Fixes für Interfaces und Basismitglieder

- **Diagnosen:** `SOC020` (Interface nicht implementiert, Fehler), `SOC021` (abstract-Mitglied der Basisklasse nicht
  überschrieben, Fehler) und `SOC022` (überschreibbares Mitglied der Basisklasse, Vorschlag). `SOC020` prüft Klassen
  und Structs, `SOC021`/`SOC022` nur konkrete Klassen; abstrakte Klassen und `System.Object` sind ausgenommen.
- **Vertrag:** `AnalysisContext` hat `Units` (alle geparsten Dokumente) und `Types` (`ITypeContractProvider`).
  `Finding` trägt optional eine `Payload`; `ImplementMembersPayload` beschreibt die fehlenden Mitglieder für den Fix.
- **Auflösung:** `SourceContracts` liest Interfaces und überschreibbare Klassenmitglieder aus dem Quelltext,
  einschließlich geerbter Interfaces/Klassen und generischer Typeinsetzung. `WorkspaceTypeContracts` im Language Server
  ergänzt referenzierte Assemblies per Reflection (`ClrContracts`), mit Alias-Namen (`i32`, `string`, `obj`, `none`)
  und generischen Argumenten. Der Compiler nutzt die Quelltextauflösung über alle CompilationUnits.
- **Code-Fixes:** `ImplementInterfaceCodeFix` erzeugt die fehlenden Interface-Methoden; `ImplementBaseClassCodeFix`
  erzeugt `override`-Methoden für abstract- und überschreibbare Basismitglieder. Die Methoden werden in einen
  vorhandenen `implement <Typ>`-Block oder in den Klassenrumpf eingefügt; ein Körper wird als
  `return default(<Typ>);` bzw. leer für `none` erzeugt. Als Signaturgrundlage dienen die Vertragstypen mit
  generischer Ersetzung.
- **Compiler:** `virtual` ist jetzt ein Schlüsselwort und Modifier; `abstract class` und `abstract func` werden
  emittiert (`TypeAttributes.Abstract`, `MethodAttributes.Abstract|Virtual|NewSlot`, ohne Körper). `override` bleibt
  `Virtual` ohne `NewSlot`. `CompileFunctionsStage` überspringt körperlose Mitglieder vor dem Aufbau der IR.
- **Tests:** `CompilerCompatibility.Tests.AbstractOverrideTests` (abstract/virtual über eine Basisreferenz),
  `LSP.Tests.ImplementMembersTests` (Interface, vorhandener `implement`-Block, generisches Interface,
  `System.IDisposable`, abstracte und virtuelle Basisklasse, nicht überschreibbare Methode).

## SOC023 – Implement-Block in eigener Datei

- **Diagnose:** `SOC023` meldet einen `implement`-Block, dessen Zieltyp in derselben Datei definiert ist; die Meldung
  nennt die vorgeschlagene Datei `<dateiname>.implementation.scs`.
- **Code-Fix:** Verschiebt den Block in diese Datei. Die neue Datei erhält die `module`-Deklaration und die `import`s
  der Ausgangsdatei; der Block wird samt Zeile und der Leerzeile davor entfernt. Das `WorkspaceEdit` nutzt
  `DocumentChanges` mit `CreateFile` und den Edits für die alte und die neue Datei (`CodeFix.NewFiles` in der
  Analyzer-API).
- **Tests:** `LSP.Tests.ImplementBlockTests` (Diagnose, andere Datei/externer Typ, qualifiziertes Ziel, Code-Fix mit
  Header, `CodeActionHandler`-DocumentChanges); `Source/docs/example.editorconfig` listet `SOC023` mit Default
  `warning`. `MSTestSample` ist entsprechend auf `MathTests.scs` und `MathTests.implementation.scs` aufgeteilt.

## MSTest-Testintegration (Phase 32)

- **Weg:** Statt eines eigenen Framework entscheidet sich Phase 32 für **MSTest**. Ein Socordia-Testprojekt setzt
  `OutputType` auf `Library`, `IsTestProject` auf `true` und referenziert `Microsoft.NET.Test.Sdk`,
  `MSTest.TestAdapter` und `MSTest.TestFramework`; die Masken `@TestClass`, `@TestMethod` (und `@DataTestMethod`)
  werden über `import Microsoft.VisualStudio.TestTools.UnitTesting;` als CLR-Attribute emittiert. Entdeckung und
  Ausführung laufen über MSTest/VSTest (`dotnet test`), Assertions kommen aus `Microsoft.VisualStudio.TestTools.UnitTesting.Assert`.
- **Compiler:** `CollectImplementationsListener.CreateMethod` emittiert jetzt Attributeen von Klassen- und
  `implement`-Methoden (`@TestMethod` ging vorher verloren). `Utils.EmitAttribute` löst Attributtypen mit dem
  Deklarationsknoten statt dem Attributesknoten auf, sodass `import` im Dokument greift; es wählt den passenden
  Konstruktor, übernimmt Konstanten-Argumente und füllt weggelassene optionale Konstruktorparameter aus ihren
  Defaults (nötig für MSTests `TestMethodAttribute(string callerFilePath = "", int callerLineNumber = -1)`).
  `Utils.Values` erkennt optionale Parameter an `Optional`/`HasDefault` (auch bei Default `null`) und liest Defaults
  auch von generisch spezialisierten Methoden (`MethodSpec`, z. B. `Assert.AreEqual<T>`).
- **Beispielprojekt:** `src/MSTestSample/MSTestSample.scsproj` mit `MathTests.scs` (`@TestClass`, zwei
  `@TestMethod` mit `Assert::AreEqual`).
- **Tests:** `CompilerCompatibility.Tests.MSTestIntegrationTests` kompiliert eine Socordia-Testassembly mit
  `MSTest.TestFramework` und führt sie über den echten MSTest-Adapter/VSTest aus (Discovery, bestandener und
  fehlgeschlagener Test, Beispielprojekt). `Socordia.Sdk` bleibt bei `0.2.1`; `MSTestSample` pinnt diese Version.
- **Editor (LSP/VSCode-Extension):** `CodeLensHandler` zeigt „Run test“ über `@TestMethod` (Filter
  `ClassName.MethodName`) und „Run tests“ über `@TestClass` (Filter `ClassName`), abgeschaltet über
  `socordia.testsCodeLens.enabled`. Der Client-Befehl `socordia.runTest` ruft `workspace/executeCommand`
  `socordia.lsp.runTest`; `ExecuteCommandHandler` führt `dotnet test <Projekt> --filter FullyQualifiedName~… --verbosity minimal`
  über `MSTestRunner` aus und meldet das Ergebnis per `window/showMessage`. Tests: `LSP.Tests.CodeLensTests`
  (Lens, Filter, Lokalisierung, Abschalten) und `LSP.Tests.MSTestRunnerTests` (Argumente, fehlendes Projekt).
- **Offen:** Kein eigener `scc test`, kein Test-Explorer; Argumente von Attributen auf Nicht-Literale (z. B.
  `typeof`) werden nicht emittiert; `@DataRow`-Parametrisierung ist nicht getestet.

## `super` – Zugriff auf die Basisklasse

- **Syntax:** `super.Member` greift in Instanzmembern einer Klasse auf Methoden, Properties und Felder der Basisklasse
  zu (wie `base` in C#). Methoden werden direkt (`call`, nicht virtuell) aufgerufen und umgehen damit eine
  Überschreibung der eigenen Klasse; die implizite Basisklasse `System.Object` ist ebenfalls erreichbar.
- **Umsetzung:** Neues Schlüsselwort `super` (`TokenType.Super`) und AST-Knoten `SuperExpression`; Auflösung und
  Codegen in `Utils.Values` (`BaseTypeForSuper`, `CreateSuperAccess`), `CallExpressionListener` (direkter Basisaufruf,
  Fehler bei abstrakten Basismembern) und `BinaryOperatorListener` (Feld-/Property-Zugriff und Zuweisung). In
  statischen Membern, Strukturen und Interfaces meldet der Compiler einen Fehler.
- **Tests:** `CompilerCompatibility.Tests.SuperTests` (Basisaufruf trotz Override, Feld/Property lesen und schreiben,
  generische Basisklasse, geerbtes `System.Object`-Member, Fehlerfall in statischer Funktion); Fixture
  `Fixtures/Features/super.scs`.
- **Doku:** `learn/src/extended/oop/classes.md`.

## `self` – Zugriff auf die aktuelle Instanz

- **Syntax:** `self` ist in Instanzmembern einer Klasse oder Struktur die aktuelle Instanz (wie C#s `this`).
  `self.Field`, `self.Property` und `self.Method(...)` greifen explizit auf Felder, Properties und Methoden zu,
  insbesondere wenn ein Parameter ein gleichnamiges Feld verdeckt; `self` kann auch als Wert übergeben oder
  zurückgegeben werden. In statischen Membern ist `self` ein Fehler; eine Zuweisung an `self` wird abgelehnt.
- **Umsetzung:** Neues Schlüsselwort `self` (`TokenType.Self`) und AST-Knoten `SelfExpression`; `Utils.CreateSelf`
  liefert den Empfänger (`Body.Args[0]`) des laufenden Members, `Utils.StorageOf` behandelt den Byref-Empfänger einer
  Struktur, und `CreateInstanceCall`/`EmitMemberStore`/`CreateMemberAccess` rechnen mit `ByrefType`-Empfängern.
  Generische Klassen und Strukturen werden über den Empfängertyp unterstützt.
- **Tests:** `CompilerCompatibility.Tests.SelfTests` (Konstruktor, verdeckter Parameter, Methodenaufruf, `self` als
  Rückgabewert, Property-Schreibzugriff, generische Klasse, Strukturmutation, Fehler im statischen Member und bei
  Zuweisung); Fixture `Fixtures/Features/self.scs`.
- **Doku:** `learn/src/extended/oop/classes.md`; Hinweise in `constructors.md`, `mixins.md` und `Deconstruct.scs`
  angepasst.

## Makros `concatId`, `generateId` und `unroll` (#236)

- **`#concatId(a, b)`:** Verbindet zwei Identifier zu einem neuen Identifier (`a`, `b` → `ab`). Beide Argumente müssen Identifier sein; alles andere meldet einen Fehler am Aufruf. Funktioniert auch in Makro-Templates mit `$name`-Platzhaltern.
- **`#generateId()`:** Erzeugt bei jedem Aufruf einen frischen, eindeutigen Identifier (`id$1`, `id$2`, …). Das `$` ist wie bei hygienischen Template-Locals für Quelltext nicht schreibbar, sodass der Name nicht mit Nutzernamen kollidiert.
- **`#unroll(name, range) { ... }`:** Fügt den Block für jeden Wert des Bereichs oder der Literalliste ein und ersetzt im Block jeden Identifier `name` durch den jeweiligen Wert. Unterstützt `1..3` (inklusive), `1..<3` (exklusiv), absteigende Bereiche (`3..1`) und Listen (`[10, 20]`); String-Literale und Membernamen nach `.`/`::` bleiben unverändert. Nicht-konstante Grenzen melden einen Fehler.
- **Completion:** `MacroExpander.BuiltinMacroNames` wird in `MacroCompletion` angeboten; nach `#` erscheinen auch die eingebauten Makros.
- **Tests:** `TestProject1.MacroCallTests.SystemMacro_ConcatId_*`, `SystemMacro_GenerateId_ProducesDistinctIdentifiers`, `SystemMacro_Unroll_*`; `LSP.Tests.MacroCompletionTests.AfterHash_OffersBuiltInMacros`.

## TargetFramework und Assembly-Metadaten (Phase 20)

- **TFM aus dem Projekt:** `TargetFrameworkAttribute` wird nicht mehr hart auf `.NETCoreApp,Version=v9.0` gesetzt. `Driver.FrameworkName` bildet ein Moniker `netX.Y` auf `.NETCoreApp,Version=vX.Y` ab. Ohne Moniker oder bei einem Nicht-.NET-Core-Moniker bleibt der bisherige Standard v9.0.
- **FrameworkDisplayName:** Das Attribut bekommt zusätzlich das benannte Argument `FrameworkDisplayName` (z. B. `.NET 11.0`), gesetzt als `CustomAttribProp` nach dem Konstruktor. Ohne Moniker bleibt `.NET 9.0`.
- **Durchreichung:** Option `--target-framework` in `DriverSettings`; MSBuild-Property `$(TargetFramework)` wird über `Socordia.CoreCompile.targets` an `SocordiaBuildTask` und von dort an den Compiler gereicht.
- **Assembly-Name und Version:** Der Name kommt aus `RootNamespace`, die Version aus `$(Version)` (`ToFullVersion`). Beides war bereits umgesetzt und ist hier nur bestätigt.
- **`InformationalVersion` bleibt unbeschrieben:** Kein Verbraucher im Compiler oder in den Tests liest es. Wird es gebraucht, kommt es als eigener Schritt dazu.
- **Tests:** `BuildTaskTests.FrameworkName_FromMoniker_WritesTheRuntimeName` (Theory mit net11.0, net8.0, leer, netstandard2.0) und `BuildTaskTests.TargetFramework_FromProject_IsWrittenToTheAssembly` (liest das Attribut aus der erzeugten DLL).

## XML-Dokumentation erzeugen (Phase 19)

Ziel: `DocComment` als `.xml`-Datei neben der Assembly ausgeben, wie in C#.

- Option `--documentation` in `DriverSettings`; MSBuild-Eigenschaft `GenerateDocumentationFile` in `Socordia.CoreCompile.props/targets` und im Task durchreichen.
- `DocComment` (wird in `Parser.ParsePoints.cs` am `Declaration` gespeichert) für Typen, Member und Parameter in ein XML-Dokument schreiben; eigener Stage oder Erweiterung von `SaveModuleStage`.
- Namen/IDs nach MSBuild-Konvention (Member-ID) bilden; Tests prüfen erzeugte XML.
- Mit LSP-Hover (`LSP/Core/DocComments.cs`) abgleichen.

Abhängigkeit: keine.


- **Option und Stage:** `--documentation` in `DriverSettings`; `DocumentationStage` schreibt nach dem Speichern der Assembly nur bei Erfolg eine `.xml`-Datei neben der DLL.
- **Member-IDs:** `T:` für Typen, `M:` für freie Funktionen und Methoden in Klassen (`M:Ns.Box.Get()`). Primitive Parameter stehen mit ihrem .NET-Namen (`System.Int32`) wie beim C#-Compiler.
- **Summary und Parameter:** `<summary>` und `<param name="…">` werden unter der Member-ID geschrieben.
- **Parser:** Doku-Kommentare an Typmitgliedern werden angenommen (`TypeMemberParser`).
- **MSBuild:** `GenerateDocumentationFile` läuft über `Socordia.CoreCompile.targets` in den Task; `CopySocordiaDocumentationFile` kopiert die Datei neben die Assembly.
- **LSP-Abgleich:** Hover und XML lesen beide aus `DocCommentOrDefault`. Die Summary stimmt überein; der Hover zeigt zusätzlich alle übrigen Tags.
- **Tests:** `BuildTaskTests.Documentation_WithSwitch_WritesSummaryUnderMemberId` (Member-IDs, Summary, Param-Texte, Ausschluss undokumentierter Funktionen).
- **Grenze:** Verschachtelte Typen werden nur auf einer Ebene dokumentiert (Typ und seine direkten Funktionen).

## Referenz-Assemblies (Phase 21, Teil)

- **`--emit-ref` und `ProduceReferenceAssembly`:** Der Compiler schreibt eine `<name>.ref.dll` neben die volle Assembly. Sie behält die öffentliche API und entfernt nicht öffentliche Member von Typen. Jeder Methodenrumpf wird durch `ldnull` + `throw` ersetzt, damit keine Implementierung ausgeliefert wird.
- **Freie Funktionen:** Der Compiler macht freie Funktionen immer öffentlich. Sie bleiben deshalb in der Referenz erhalten.
- **Ausgabe:** `CopySocordiaReferenceAssembly` kopiert die Referenz in den Ausgabeordner, neben die Assembly.
- **Tests:** `BuildTaskTests.EmitReference_WithSwitch_WritesStrippedReferenceNextToFullAssembly` (öffentliche Funktion bleibt, Aufruf wirft `NullReferenceException`) und `EmitReference_WithoutSwitch_WritesNoReference`.
- **Geprüft am Beispielprojekt:** `Sample.ref.dll` liegt neben `Sample.dll`. Die öffentliche API ist identisch, die volle `main` hat echten Code, die Referenz nur den Wurf.
## Phase 9 – async/await mit der .NET-11-Runtime-Async-API (aus ROADMAP.md)

- **Syntax:** `async func Name(...): Task`, `Task<T>`, `ValueTask` oder `ValueTask<T>` markiert eine
  Runtime-Async-Methode. `await <Ausdruck>` ist ein Präfix-Ausdruck (auch als Ausdruck-Statement) und bindet enger
  als binäre Operatoren. In einer `async`-Funktion liefert `return` den Ergebniswert von `Task<T>`/`ValueTask<T>` bzw.
  keinen Wert bei `Task`/`ValueTask`; `return;` wird unterstützt.
- **Umsetzung:** `Modifier.Async`/`TokenType.Async`/`TokenType.Await` und `AwaitExpression` im Parser/AST.
  `RuntimeAsync` setzt `MethodImplAttributes.Async` (`0x2000`), prüft die Rückgabetypen und erzeugt Aufrufe an
  `System.Runtime.CompilerServices.AsyncHelpers.Await` (`Task`/`ValueTask` bzw. die generische Überladung).
  `ReturnStatementListener`, `IfStatementListener`, `ThrowStatementListener` und `CompileFunctionsStage` verwenden
  für den logischen Rückgabewert den Ergebnistyp der Task/ValueTask-Signatur. Da Cilica den IR-Verifier gegen die
  deklarierte Signatur prüft, wird für die IL-Erzeugung vorübergehend der logische Rückgabetyp gesetzt und danach die
  Metadaten-Signatur wiederhergestellt.
- **Nebenfix:** `ReturnStatementListener` behandelt ein nacktes `return;` (`EmptyNode`) als wertloses `none`, statt in
  `Utils.CreateValue` mit `NotImplementedException` abzubrechen. Das war für `Task`/`ValueTask`-Funktionen mit
  vorzeitigem Rückgabewert nötig.
- **Diagnosen:** Der Compiler meldet eigene Fehler für `async` ohne Körper (abstract/extern), für `return <Wert>` in
  `Task`/`ValueTask`-Funktionen und für `return;`/`return none;` in `Task<T>`/`ValueTask<T>`-Funktionen, statt an
  Cilicas IR-Verifier zu scheitern. Zusätzlich warnt der Built-in-Analyzer `SOC024` vor `async`-Funktionen ohne
  `await` (siehe unten).
- **Tests:** `CompilerCompatibility.Tests.AsyncAwaitTests` (Ausführung aller vier Rückgabetypen auf .NET 11, gesetztes
  `MethodImplAttributes.Async`, Suspension über `Task::Delay`, Ziel-Framework-Fehler unter `net10.0`, ungültiger
  TFM-Name, `await` außerhalb von `async`, ungültiger async-Rückgabetyp, `await` auf Nicht-Task, Rückgabewert in
  `Task`, fehlender Rückgabewert in `Task<T>`, `async` ohne Körper, `async` auf Nicht-Funktion); Fixture
  `Fixtures/Features/async-await.scs` und Fehlerfixtures `Fixtures/Errors/async-target-framework.scs`,
  `async-invalid-return.scs`, `await-outside-async.scs`, `await-non-task.scs`, `async-task-return-value.scs`,
  `async-task-result-no-value.scs`, `async-without-body.scs`, `async-modifier-non-function.scs`. `BuildTaskTests` prüft
  die TFM-Durchreichung und das Feature-Gate über MSBuild.
- **Grenzen:** `async` ist nur auf Funktionen erlaubt; die Rückgabe muss `Task`, `Task<T>`, `ValueTask` oder
  `ValueTask<T>` sein. Das Feature setzt ein Zielframework ab `net11.0` voraus; die Laufzeit muss die .NET-11-
  Runtime-Async-API (`AsyncHelpers`) bereitstellen.

## SOC024 – Async-Funktion ohne await (Teil von Phase 26)

- **Diagnose:** `SOC024` warnt (Default `warning`, Kategorie `Usage`) bei einer `async`-Funktion mit Körper, die kein
  `await` enthält: `Async function '<Name>' does not await; remove 'async' or await a task.` Funktionen ohne Körper
  (`abstract`/`extern`) überlässt die Regel dem Compiler-Fehler aus Phase 9.
- **Umsetzung:** `AsyncWithoutAwaitAnalyzer` in `src/Socordia.Analyzers.BuiltIn/Diagnostics/`, registriert in
  `BuiltIn.cs`; der Schweregrad ist über `socordia_diagnostic.SOC024.severity` in `.editorconfig` steuerbar. Der
  Eintrag steht in `VSCode-Extension/Source/docs/example.editorconfig`.
- **Tests:** `CompilerCompatibility.Tests.AnalyzerRunnerTests` (Warnung im Build, kein Fund bei `await`),
  `LSP.Tests.AsyncRulesTests` (Fund, kein Fund bei `await`, Registrierung im `AnalyzerRegistry`);
  `EditorConfigSeverityTests` prüft den Default in der Beispiel-`.editorconfig`.
- **Code-Fix:** `AsyncWithoutAwaitCodeFix` in `VSCode-Extension/LSP/Analysis/CodeFixes/` entfernt `async` und
  erhält die Tasksignatur mit `Task::get_CompletedTask()`/`ValueTask::new()` bzw.
  `Task::FromResult`/`ValueTask::FromResult`; Tests in `LSP.Tests.AsyncRulesTests`.

## Phase 20 – TargetFramework und Assembly-Metadaten (aus ROADMAP.md)

- **Assemblyname und Version:** Der Assemblyname kommt aus `--root-namespace` (sonst `Socordia.Output`). Die Assemblyversion
  kommt aus `--version`/`$(Version)` mit vier Teilen; ein Vorabversions- oder Build-Suffix wird vorher abgeschnitten.
  Test: `BuildTaskTests.AssemblyNameAndVersion_ComeFromTheProject`.
- **Nicht umgesetzt, bewusst:** `InformationalVersion` wird nicht geschrieben. Es gibt keinen Verbraucher, der die volle
  Versionszeichenkette mit Vorabversion braucht.

## Sprachfeatures mit Mindest-Target-Framework (Phase 20)

- **Modell:** `TargetFrameworkVersion` parst Moniker wie `net11.0` und `.NETCoreApp,Version=v11.0`. `LanguageFeatures`
  ist die zentrale Liste der Features mit Mindestversion; aktuell `AsyncAwait` mit Minimum `net11.0`.
  `LanguageFeatureStage` prüft die kompilierte Zielversion gegen die deklarierten Features und meldet z. B.
  `async/await requires target framework net11.0 or later (current target framework: net10.0).`
- **Konfiguration:** CLI-Option `--target-framework` (Default `net11.0`) und die MSBuild-Eigenschaft
  `$(TargetFramework)` werden über `DriverSettings`/`SocordiaBuildTask` an den Compiler gereicht. Die Assembly-Metadaten
  (`TargetFrameworkAttribute`) verwenden dieselbe Version. Normale Sprache bleibt für ältere Ziele wie `net10.0`
  kompilierbar; nur Features mit höherem Minimum werden abgelehnt.
- **Neues Feature mit Minimum:** Eintrag in `LanguageFeatures` (Name + `TargetFrameworkVersion`), Prüfung in
  `LanguageFeatureStage` an der passenden AST-Stelle und ein `BuildTaskTests`-Fall, der das Fehlen unterhalb und das
  Funktionieren ab der Mindestversion belegt.
- **Tests:** `BuildTaskTests.TargetFramework_Net10_AllowsNormalCode_AndWritesMetadata`,
  `TargetFramework_Net10_RejectsAsyncAwait`, `TargetFramework_Net11_CompilesAsyncAwait_AndWritesMetadata` sowie
  `AsyncAwaitTests`.

## Phase 27 – Analyzer-Pakete, Templates und NuGet-Konvention (aus ROADMAP.md)

- **Projektsystem-Schema:** `Socordia.ProjectItemsSchema.xaml` deklariert jetzt
  `<ItemType Name="SocordiaAnalyzer" DisplayName="Socordia analyzer" />`. Damit kennt das Projektsystem das Item, das
  `SocordiaBuildTask` als `Analyzers` erhält und das `ProjectModel` des Language Servers im Editor liest.
- **Refactoring-Template:** `socordia-templates` enthält `content/refactoring` mit dem Kurznamen
  `socordia-refactoring` (`Refactoring1.scsproj`, `Refactoring1Refactoring.scs`, `.editorconfig`,
  `.template.config/template.json`). Der Beispiel-Provider implementiert `IRefactoringProvider` („Add a final
  newline“), setzt `IsAnalyzer=true` und wird dadurch wie Analyzer unter `analyzers/socordia/` gepackt. Der Language
  Server lädt `IRefactoringProvider` aus denselben Analyzer-Assemblys (`AnalyzerRegistry`).
- **Editor-Pakete:** `ProjectModel` löst `<PackageReference>` im NuGet-Cache auf und reicht DLLs aus
  `analyzers/socordia/` an `ReachableAnalyzers` weiter. Damit laufen paketierte Analyzer, Code-Fixes und
  Refactorings auch im Language Server, nicht nur im Build. Test:
  `LSP.Tests.ProjectModelTests.APackageAnalyzerIsReachableAsAnAnalyzer`.
- **Dokumentation:** `docs/analyzers.md` und `socordia-templates/README.md` beschreiben beide Vorlagen, das
  `<SocordiaAnalyzer>`-Item und die Paketkonvention. Die früher umgesetzten Teile (Analyzer-/Code-Fix-Vorlage,
  `.editorconfig`-Dateivorlage, `IsAnalyzer`) stehen oben unter „SDK-Phasen und Teile von Phase 27 und 30“.
- **Verifikation:** Template-Paket mit `dotnet pack` gebaut und in einer isolierten Template-Hive installiert
  (`dotnet new list` listet sechs Vorlagen inklusive `socordia-refactoring`); `dotnet new socordia-refactoring -n
  MyRefactoring` erzeugt `.editorconfig`, `MyRefactoring.scsproj` und `MyRefactoringRefactoring.scs`; `dotnet build`
  endet mit 0 Fehlern (4 Warnungen), `dotnet pack` erzeugt ein Paket mit `analyzers/socordia/MyRefactoring.dll`.
  Der Schema-Eintrag ist durch `CompilerCompatibility.Tests.ProjectItemsSchemaTests.ProjectItemsSchema_DeclaresSocordiaAnalyzerItem`
  abgesichert.

## Phase 33 – LSP-Ergänzungen (aus ROADMAP.md)

- **Doku-Kommentar-Vervollständigung:** `LSP/Core/DocCommentCompletion.cs` erkennt `///`-Zeilen und schlägt XML-Tags
  nach `<`/`</`, Attribute nach dem Tag-Namen und Werte für `name`, `cref` und `langword` vor. Werte werden aus der
  deklarierten Funktion bzw. dem Typ gelesen (Parameter, Typparameter, Deklarationsname). `CompletionHandler` fängt
  diesen Fall vor dem `CaretContextResolver` ab, weil `///` sonst als gewöhnlicher Kommentar gilt. Unvollständige
  XML-Dokumente werfen beim Parsen keinen Fehler mehr (`DocComment.cs` fällt auf `<root />` zurück), damit das Tippen
  die Dokumentanalyse nicht abbricht. Tests: `LSP.Tests.DocCommentCompletionTests`.
- **Cross-Assembly-Rename:** `ProjectModel.RelatedProjectDirectories` lädt die Projekte einer Solution (`*.sln`/`*.slnx`)
  oder die Geschwisterprojekte im übergeordneten Ordner; `Workspace.OpenProjectNeighborhood` lädt sie vor dem
  Rename-Suchlauf. `RenameHandler` verwendet diesen Einstieg, sodass Verwendungen auch in referenzierenden
  `.scsproj`-Projekten umbenannt werden. Test: `RenameHandlerTests.Rename_ReachesAUseInAReferencingProject`.
- **„Go to Base“/Type-Hierarchy:** `TypeHierarchyHandler` liefert als Supertypes Basisklasse, Interfaces und Mixins
  und als Subtypes alle Typen, die den Namen erweitern oder einbinden. `ImplementationHandler` findet zusätzlich
  Basisklassen-/Interface-Implementierungen und `implement`-Blöcke. Tests: `LSP.Tests.TypeHierarchyTests`.
- **Code-Fixes:** `EmptyBlockCodeFix` entfernt einen leeren `if`-Block (SOC010, sofern kein `else` folgt);
  `AsyncWithoutAwaitCodeFix` entfernt `async` bei SOC024 und erhält die Tasksignatur: `Task`/`ValueTask` erhalten
  `Task::get_CompletedTask()`/`ValueTask::new()`, `Task<T>`/`ValueTask<T>` wrappen Rückgabewerte in
  `Task::FromResult`/`ValueTask::FromResult`. Beide sind im `AnalyzerRegistry` registriert; doppelte Registrierungen
  von `NamingPrefixCodeFix` und `TrailingWhitespaceCodeFix` sind entfernt. Tests: `ExtraRulesTests`,
  `AsyncRulesTests`.
- **VS-Design-Time-Build:** `Socordia.ProjectSystem.targets` füllt `MscCommandLineArgs` und gibt sie als
  `_CompilerCommandLineArgs` aus `CompileDesignTime` zurück. Enthalten sind Quelldateien, `--output-type`,
  absoluter `--output-path`, `--root-namespace`, `--target-framework`, `--version`, `--olevel`, Debug-Flags,
  Nicht-Framework-Referenzen sowie direkte und paketierte Analyzer (`analyzers/socordia/`). Framework-Referenzen
  werden wie im `SocordiaBuildTask` übersprungen, weil der Compiler sie über seine Trusted Search Paths auflöst und
  geladene Referenz-Assemblies sonst primitive Typen in Attributeen verdecken. `CompileDesignTime` hängt nicht mehr
  vom `Compile`-Ziel ab und startet daher keinen Build. Test:
  `CompilerCompatibility.Tests.DesignTimeBuildTests.CompileDesignTime_ReturnsCompilerArgumentsWithoutCompiling`
  (Restore, `dotnet msbuild -t:CompileDesignTime`, Prüfung der Argumente und dass keine Ausgabe erzeugt wird).
- **Offene Grenzen:** Das Teilen von Formatter/Refactorings mit der `scc`-CLI wartet auf Phase 24; Code-Fixes für die
- **Geteilter Formatter:** Der Formatter liegt in `Socordia.Formatting` und wird vom LSP (`DocumentFormattingHandler`)
  und von `scc format` genutzt. `scc format` schreibt nur geänderte Dateien, `--check` nennt sie ohne zu schreiben,
  und Dateien mit Syntaxfehlern werden nicht überschrieben. Tests: `CompilerCompatibility.Tests.FormatCommandTests` sowie
  die Formatter-Tests in `LSP.Tests.DocumentFormattingTests`.
- **Offene Grenzen:** Code-Fixes für die geplanten Phase-26-Analyzer können erst mit diesen entstehen. Die Diagnosen
  SOC004, SOC011, SOC012, SOC013 und SOC015 haben weiterhin keinen Code-Fix. Das Teilen von Refactorings wie Rename mit
  der CLI braucht eine Workspace-Abstraktion und ist eine eigene Aufgabe.

## SOC030 – Doppelte Member (Teil von Phase 33)

- **Diagnose:** SOC030 (Schweregrad rror, Kategorie Structure) meldet ein Member, das in derselben Klasse schon
  einmal deklariert ist. Eine Property oder ein Feld ist durch seinen Namen bestimmt. Eine Funktion ist durch ihren Namen
  und die Typen ihrer Parameter bestimmt, deshalb sind Überladungen mit anderen Parametertypen erlaubt.
- **Umsetzung:** DuplicateMemberAnalyzer in Socordia.Analyzers.BuiltIn/Diagnostics, registriert in BuiltIn.cs.
  Der Analyzer arbeitet nur auf dem AST und braucht keine Typauflösung.
- **Tests:** AnalyzerRunnerTests.DuplicateMember_ReportsRepeatedPropertyAndSameSignatureFunction_NotOverloads prüft
  eine doppelte Property, eine doppelte Funktion mit gleichen Parametertypen und eine Überladung, die nicht gemeldet wird.
## Sprachversionen mit Feature-Zuordnung (Phase 37)

- **Stufen:** SocordiaLangVersion (MSBuild, Standard latest) und --lang-version reichen eine Sprachstufe an den Compiler durch. latest aktiviert alle stabilen Features, xperimental zusätzlich Features in Arbeit, eine Zahl die Features bis zu dieser Version. Ungültige Werte melden einen Fehler.
- **Feature-Tabelle:** LanguageFeatures ist die zentrale Stelle. Jedes Feature hat Name, Target-Framework-Minimum, Sprachversions-Minimum und ein Experimental-Flag.
- **Prüfung:** LanguageFeatureStage prüft ein Feature zusätzlich zum Target-Framework gegen die gewählte Stufe und meldet, welche Version es braucht.
- **Umsetzung:** LanguageVersion in SocordiaC/Compilation, LanguageFeature um MinimumVersion und Experimental erweitert.
- **Tests:** AsyncAwaitTests.LanguageVersion_SelectsFeaturesByTier, LanguageVersion_RejectsUnknownText und InvalidLanguageVersion_IsCompilerError.
- **Offen:** Die Diagnose als LSP-Code-Fix (Version auf das Minimum anheben) ist noch nicht umgesetzt. Die Stufen wirken derzeit auf sync/await, das einzige eingetragene Feature.

## Phase 31 – Echter Debugger (aus ROADMAP.md)

- **Umsetzung:** Der Debug-Adapter (VSCode-Extension/DebugAdapter) ist kein MockRuntime mehr, sondern leitet DAP an netcoredbg weiter. Ein launch auf .scs/.scsproj baut in Debug, eine DLL braucht ihre 
untimeconfig.json. Die PDB kommt aus DebugSymbols in SaveModuleStage.
- **Handprobe:** Ein mit --debug-symbols --is-debug --output-type Exe kompiliertes Fixture stoppt auf einem Breakpoint in Zeile 8 in main(). Stack, Locals (i, 	otal, done) und 
ext funktionieren über den echten Adapter mit netcoredbg.
- **Tests:** DebugAdapter.Tests (LaunchPreparationTests, NetcoredbgLocatorTests). DebugSymbolsTests prüft PDB, Sequenzpunkte und Locals.
- **Offen:** Die DAP-Sitzung (Breakpoint, Stepping, Locals) ist nur von Hand geprüft, nicht automatisiert. .scsproj-Builds scheitern derzeit am SDK-Pfad (The method or operation is not implemented im Build-Task, siehe Multi-Targeting). Ein direkter .scs-Start braucht eine handgeschriebene 
untimeconfig.json.
## Phase 18 – Diagnose-Unterdrückung in der Sprache (aus ROADMAP.md)

Umgesetzt als @SuppressMessage("Kategorie", "ID", Justification = "...") statt @Supress("SOC900"). Die Attribute
unterdrückt einen Befund nur innerhalb der annotierten Deklaration, nur für die genannte ID, und nur mit nichtleerer
Begründung. Build und LSP nutzen denselben Filter SuppressionFilter (AnalyzerRunner, AnalysisRunner).

- Belege: SuppressMessageTests (Treffer innen, außerhalb, andere ID, leere und fehlende Begründung sowie der
  AnalyzerRunner-Pfad); SuppressMessageCodeFixTests (LSP-Fix schreibt `"SOC"` und den Filter wirkt danach).
- Offen bleibt die Metadaten-Emission der Begründung: Cilica kann benannte Argumente nicht kodieren
  (CustomAttrib.EncodeNamedArgs), siehe Proposal suppress-message.md. Ein Analyzer für ungenutzte Unterdrückungen und
  eine Prüfung des Attributziels fehlen noch.

## Phase 17 – Diagnose-Steuerung im Build (aus ROADMAP.md)

Umgesetzt wie MSBuild für C#: `TreatWarningsAsErrors`, `WarningsAsErrors` und `NoWarn` werden von `SocordiaBuildTask`
an `DriverSettings` übergeben, und `scc` bietet `--treat-warnings-as-errors`, `--warn-as-error` und `--nowarn`
(IDs mit `;` getrennt). Die Stufe wirkt einmal am Ende von `Driver.Compile`, also für Analyzer-Befunde, Compiler-Fehler,
den Ausnahmepfad und `check`/`build` gleichermaßen (`DiagnosticPolicy`). Ein Befund trägt seine Regel-ID jetzt in
`Message.Code`; `NoWarn` unterdrückt nur Warnungen, nie Fehler.

- Abweichung vom Fahrplan: Die Stufe sitzt nicht in `PrintErrorsStage` und `AnalyzerRunner.ToMessage`, sondern am Ende
  der Pipeline, damit alle Meldungsquellen einheitlich behandelt werden.
- Die Warnstufen liegen in einer Datei in `obj`, die `CoreCompile` als Eingabe hat. Eine Änderung nur an diesen
  Eigenschaften baut daher neu.
- Belege: `BuildTaskTests` (Warnung zu Fehler, `NoWarn` unterdrückt, `TreatWarningsAsErrors`); `scc check` mit
  `--nowarn`, `--warn-as-error` und `--treat-warnings-as-errors` auf einer Quelle mit SOC012.
- Die Regel-ID steht im JSON-Ausgabeformat von `scc check`, `build` und `doc` als optionales Feld `id` (Phase 24).

## 12.17 – .NET-Events (aus ROADMAP.md)

Events sind eigene Member mit einem Delegate-Typ. Umgesetzt sind feldbasierte Instanz- und statische Events, das
Abonnieren und Abmelden über `+=` und `-=` (auch als `Typ::Event`), `raise` zum Auslösen, importierte Events
über Metadaten, LSP-Unterstützung und die Diagnosen.

- Abweichung von der Syntax im Fahrplan: `public event` wird akzeptiert, aber als Deklaration `event Name: Delegate;`
  geschrieben. Ausgelöst wird mit `raise Name(wert);` statt `self.Changed(wert);`.
- Gleichzeitiges An- und Abmelden verliert keine Aktualisierungen. `EventHandlers.Add` und `Remove` in
  `Socordia.Runtime` sperren den Zugriff auf das Backing Field. Die Sperre gilt prozessweit für alle Events.
- Belege: `EventTests` (Metadaten, Reihenfolge, Abmeldung, Aufruf ohne Abonnenten, C# abonniert Socordia und umgekehrt,
  Nebenläufigkeit, statische importierte Events) und die Fehlerfixtures `event-*.scs` für Nicht-Delegate,
  falschen Handler, Auslösen von außen und direkte Zuweisung.
## 12.12a – Eigene Delegate-Typen (aus ROADMAP.md)

`delegate Name(parameter) -> typ;` deklariert einen Delegate-Typ mit `Invoke`, abgeleitet von `System.MulticastDelegate`.
Eine Variable dieses Typs nimmt eine Funktion mit passender Signatur auf und wird wie eine Funktion aufgerufen. Der Aufruf
prüft Argumentanzahl und -typen gegen `Invoke`. Die Deklaration kann mit `public` stehen, mit oder ohne Rückgabetyp.

- Der Parser-Stub `DelegateDeclarationParser` ist ersetzt; `delegate` bleibt Schlüsselwort.
- Belege: `DelegateTypeTests` (Signatur, Aufruf über Variable, Funktion als Argument, falsche Anzahl und falscher Typ,
  falsche Funktionssignatur) und das Feature-Fixture `delegate-modifiers.scs` für `public` mit und ohne Rückgabe.
## 12.13 – Lambdas und Closures (aus ROADMAP.md)

Lambdas sind als Ausdruck `(params) => ausdruck` und als Block `(params) => { ... }` umgesetzt, auch `static`. Sie
binden an den erwarteten Delegate-Typ (`Func<...>` oder `Action`), ohne Zieltyp wird der Typ aus einem Ausdruckskörper
abgeleitet.

- Closures: Eine `let`-Variable, die ein Lambda liest, liegt in einer gemeinsamen Box. Lambda und Funktion sehen
  dieselbe Variable, und eine Änderung nach dem Erzeugen des Lambdas ist sichtbar. Schreiben aus dem Lambda funktioniert
  im Blockrumpf, wie in C#.
- `static`-Lambdas, die eine Variable erfassen, sind ein Fehler an der Lambda.
- Ein Blockrumpf ohne Zieltyp ist ein Fehler, weil es keinen Ausdruck zum Ableiten gibt.
- Belege: `LambdaExecutionTests` (Ausdruck und Block, Closure-Lesen, Closure-Änderung nach Erzeugung, Schreiben aus dem
  Block, `static` mit und ohne Erfassung, Blockrumpf ohne Zieltyp).
## 12.13a – Restarbeiten an Lambdas und Closures (aus ROADMAP.md)

Die offenen Reste von 12.13 sind umgesetzt.

- **`for`-Schleifenvariablen:** Liest ein Lambda die Schleifenvariable, bekommt jeder Durchlauf eine eigene Box mit dem
  aktuellen Wert. Jedes Lambda behält so den Wert seines Durchlaufs. Der Zähler selbst bleibt unverändert. Das ist die
  Semantik von `foreach` in C#, nicht die von `for`, dessen Zählvariable dort geteilt ist.
- **Deconstruction:** Namen aus `let (a, b) = ...` werden geboxt, wenn ein Lambda sie liest. `out`-Ziele bleiben als
  Adressen ohne Box.
- **Verschachtelte Lambdas:** Ein `let` im Rumpf eines Lambdas wird geboxt, wenn ein darin verschachteltes Lambda es liest.
- Belege: `LambdaExecutionTests` (Schleifen-Lambdas behalten ihren Durchlauf, verschachtelter Zugriff) und
  `DeconstructionTests` (Name aus Deconstruction wird von einem Lambda gelesen).
## 12.8 – Benannte Argumente (aus ROADMAP.md)

Sprachstufe 2. `name: ausdruck` bindet an den Parameternamen; Positionsargumente stehen vor benannten
Argumenten, benannte Argumente dürfen untereinander umsortiert werden. Optionale Parameter dürfen
ausgelassen werden, auch als Lücke zwischen übergebenen Argumenten.

- **Bindung:** `NamedArgumentBinder` bildet die Argumente pro Überladung auf Namen und Positionen ab; danach
  gelten die bestehenden Regeln für Typen, Konvertierungen und generische Inferenz. Unbekannte Namen,
  doppelte Belegung, fehlende Pflichtargumente, Positionsargumente nach benannten und zu viele Argumente
  werden gezielt gemeldet.
- **Auswertung:** Die Argumente werden in Quellreihenfolge und genau einmal ausgewertet. Ein benanntes
  `params`-Argument steht für das ganze Array.
- **Aufrufpfade:** Freie Funktionen, Instanz- und statische Member, Konstruktoren, Primary-Constructor-Aufrufe,
  Delegates sowie importierte .NET-Methoden und -Konstruktoren. Parameternamen und optionale Standardwerte
  aus C#-Assemblys sind verfügbar.
- **LSP:** Die Parameter-Completion schlägt nach Positions- und benannten Argumenten nur freie Namen aus
  passenden Überladungen vor und filtert nach dem getippten Präfix. Die Signaturhilfe wählt eine zu den
  benannten Argumenten passende Überladung und markiert den aktuellen benannten oder nächsten freien
  Parameter; `,` löst die Completion aus.
- **Belege:** `NamedArgumentTests` (argumentbasierte Überladungswahl, umgeordnete Argumente mit
  Seiteneffekten, Lücken, `params`, Generics, Instanzmethoden und Konstruktoren, importierte .NET-Methoden,
  optionale Parameter aus C#), Fixtures `named-argument-comprehensive`, `named-argument-bcl`,
  `named-argument-csharp` sowie Fehlerfixtures für doppelte, unbekannte, fehlende und nach benannten
  stehende Positionsargumente. LSP: `NamedArgumentCompletionTests` und `SignatureHelpTests`.

## 12.16 – Aufruferinformationen für Argumente (aus ROADMAP.md)

Sprachstufe 2. Ein `string`-Parameter mit Standardwert nimmt beim Weglassen den Text eines anderen Arguments auf.

- **`@CallerArgumentExpression("name")`:** Der Parameter bekommt den geschriebenen Ausdruck des gebundenen Arguments. Das
  Attribut wird als .NET-`CallerArgumentExpressionAttribute` geschrieben, C#-Aufrufer sehen es also ebenfalls.
- **`@CallerArgumentName("name")`:** Socordia-Erweiterung. Liefert den geschriebenen Namen eines Bezeichners oder des
  letzten Members eines direkten Feldzugriffs (`order.Total` → `Total`). Andere Ausdrücke behalten den Standardwert. Die
  Marke ist Socordia-Metadatum (`Socordia.Core.CompilerService.CallerArgumentNameAttribute`).
- **Bindung:** Die Auffüllung läuft nach der Bindung der benannten und positionalen Argumente. Ein explizit übergebener
  Wert hat Vorrang, und ist das referenzierte Argument selbst ausgelassen, bleibt der Standardwert.
- **Aufrufpfade:** Freie Funktionen, statische Member eines Typs, Konstruktoren, Instanzmember und `super`-Aufrufe.
- **Diagnosen** (an der Funktion gemeldet): kein Stringliteral als Name, unbekannter Parametername, Ziel kein `string`,
  Ziel ohne Standardwert.
- Belege: `CallerInfoTests` (Positions- und benannte Argumente, Ausdruck, explizites Überschreiben, Namensfelder,
  Ausdruck ohne Name, Ablehnung der vier Fehlerfälle). Ohne die Auffüllung schlagen die Auslassungs- und Namenstests fehl.
- Behoben: Eine Methode eines `implement`-Blocks bekam ihre Standardwerte nicht in die Metadaten. Ein Aufruf, der einen
  Parameter mit Standardwert ausließ, fand sie deshalb nicht (`No matching member`). Die Flags `HasDefault`/`Optional` und
  der Wert werden jetzt geschrieben, wie bei freien Funktionen. Beleg: `MemberWithOmittedDefaultIsFoundAndUsesItsDefault`
  prüft Instanz- und Typ-Statikaufruf, und die Suite läuft ohne Regression. Ein Mutationstest (ohne Korrektur) schlägt rot aus.
- Behoben: Innerhalb des Strings von `@CallerArgumentExpression("…")` und `@CallerArgumentName("…")` werden die
  Parameternamen der Funktion vorgeschlagen (VSCode-Extension, `CallerArgumentCompletion`, Commit `d5ae8a0`). Beleg:
  `CallerArgumentCompletionTests` (erkannter String, Parameterliste in Reihenfolge, gewöhnliches Attribut außerhalb).
  Ein Mutationstest mit nur einer Marke schlägt rot aus. Die LSP-Suite läuft mit 411 bestandenen Tests.

## 12.15 – Asynchrone Sequenzen (aus ROADMAP.md)

Sprachstufe 3. Konsumiert und erzeugt .NET-asynchrone Sequenzen über `IAsyncEnumerable<T>` und
`IAsyncEnumerator<T>`.

- **Konsumieren:** `await for x in sequence { … }` (und die Schreibweise `for await x in sequence { … }`) ist nur in
  asynchronen Rümpfen erlaubt. Die Quelle wird einmal ausgewertet, der Enumerator über `GetAsyncEnumerator()` geholt
  und `MoveNextAsync()` je Iteration abgewartet. `DisposeAsync()` wird nach erfolgreichem Holen bei regulärem Ende,
  `break`, `return` und einer Exception genau einmal abgewartet; `continue` setzt die Schleife fort. Es wird weder
  gepuffert noch parallelisiert. Das asynchrone Enumerationsmuster akzeptiert auch `WithCancellation(token)`.
- **Erzeugen:** `async func … -> IAsyncEnumerable<T>` bzw. `IAsyncEnumerator<T>` mit `yield return`/`yield break`.
  Der Rumpf startet erst bei der Enumeration, nicht beim Aufruf; jede Enumeration beginnt frisch. Das funktioniert in
  freien Funktionen, Instanzmethoden (einschließlich struct-Empfängern), generischen Funktionen und generischen
  deklarierenden Typen. `@EnumeratorCancellation` bindet einen Token-Parameter an den von `WithCancellation(token)`
  übergebenen Token; ein Token aus der Umgebung wird nicht implizit verwendet.
- **Diagnosen und Gating:** Fehler für `await for` außerhalb von `async`, nicht asynchron enumerierbare Quellen (z. B.
  `i32` oder synchrones `IEnumerable<T>`), falsche Elementtypen bei `yield return`, `async`-Iteratoren ohne `yield`,
  synchrone Rückgabetypen, `out`-Parameter, `yield` in `try`, `@EnumeratorCancellation` auf einem Nicht-Token-Parameter
  sowie Sprachversion unter 3 und Target-Framework unter `net11.0`.
- **LSP:** In asynchronen Rümpfen wird nach `for` `await` und nach `await` `for` vorgeschlagen; in synchronen Rümpfen
  nicht. Der Typ der Schleifenvariable wird aus dem Elementtyp der Sequenz ermittelt, auch bei `WithCancellation(...)`.
- **Belege:** Fixtures `Fixtures/Features/await-for.scs` und `Fixtures/Features/async-iterator.scs`,
  Fehler-Fixtures `Fixtures/Errors/await-for-*.scs` und `Fixtures/Errors/async-iterator-*.scs`; Tests `AwaitForTests`
  (Summe, `break`, Freigabe bei Ende/`break`/`return`/Exception, `WithCancellation` mit Abbruch und genau einer
  Freigabe, `for await`-Alias und Ablehnungen) sowie `AsyncIteratorTests` (Reihenfolge, manuelles `MoveNextAsync`,
  `await` zwischen `yield`s, `yield break`, Verzögerung, frische Enumeration, C#/Socordia in beide Richtungen,
  Instanz-/struct-/generische Fälle, `@EnumeratorCancellation`, `DisposeAsync`, Gating und alle Fehlerfälle). LSP:
  `AsyncLoopTests` (Hover-Typ der Schleifenvariable und Completion in async/sync Rümpfen).
- **Offen:** Byref-like-Werte über Suspendierungspunkte (relevant, sobald `Span<T>` aus Phase 12.1 umgesetzt ist);
  asynchrone LINQ-Abfragen bleiben ein eigener Schritt.

## Phase 5 – Compiler-Kompatibilitätstests (aus ROADMAP.md)

Alle drei Testgruppen sind umgesetzt.

- **Metadaten-Vergleich mit einer C#-Referenz:** Typen und Methoden der C#-Referenz `CSharpSource.dll` werden mit der
  Socordia-Fassung derselben Deklarationen verglichen, beide aus den Metadaten gelesen (`PEFile`, `MetadataReader`).
  Einzige bekannte Abweichung: C# erzeugt auf einem Delegaten zusätzlich `BeginInvoke` und `EndInvoke`; Socordia tut das
  noch nicht, deshalb werden die beiden im Vergleich ausgenommen.
- **IL-Vergleich mit einem Disassembler:** `ICSharpCode.Decompiler` 11.3 (`ReflectionDisassembler`) liest die IL von
  `Add`, `Sub`, `Mul` und `Identity` auf beiden Seiten. Verglichen werden die Lade- und Rechenbefehle, nicht der ganze
  Rumpf: ein Debug-Build der C#-Referenz fügt eine lokale Variable und Sprünge hinzu, die das Ergebnis nicht ändern. Ein
  Mutationstest (`mul` durch `add` ersetzt) schlägt genau die `Mul`-Zeile rot aus.
- **Verzweigung und Schleife als Verhalten:** Ein Opcode-Vergleich passt für `if` und `while` nicht, weil die beiden
  Compiler dieselbe Bedingung unterschiedlich ausdrücken (`cgt`+`brfalse` gegen `ble.s`). Deshalb werden `Max` (mit
  `if`) und `Sum` (mit `while`) auf denselben Eingaben aufgerufen und die Ergebnisse verglichen (`ControlFlowComparisonTests`).
  Ein invertierter Vergleich in `Max` lässt genau die vier `Max`-Fälle rot werden.
- Belege: `MetadataComparisonTests` (Metadatenvergleich, IL-Vergleich von `Add`, `Sub`, `Mul`, `Identity`) und
  `ControlFlowComparisonTests` (Verhalten von `Max` und `Sum`).
- **SDK-Beispiel als End-to-End-Test:** `SdkSampleTests` kompiliert `SdkSample/program.scs` mit dem Compiler dieses Repos,
  ruft `main` auf und prüft die Ausgabe `Hello World`. Ein Mutationstest (falscher Erwartungstext) schlägt rot aus.
  Das Projekt `Sample.scsproj` baut weiterhin nicht, weil `Socordia.Sdk` 0.2.1 nicht als Paketquelle registriert ist.
- Behoben: Ein Delegat erzeugt `BeginInvoke` und `EndInvoke` wie C#, mit denselben Parametern und Flags. Die Methoden sind
  laufzeitimplementiert wie `Invoke`. Beleg: der Metadatenvergleich prüft jetzt die volle Menge der öffentlichen Member und
  die Parameter von `BeginInvoke`/`EndInvoke` (`DelegateAsyncPairHasTheSameParametersAsTheCSharpReference`). Ein
  Mutationstest mit falschem Parameternamen schlägt rot aus.
- Offen: Der IL-Vergleich deckt nur einfache arithmetische Methoden ab. Verzweigung und Schleife werden über das
  Verhalten geprüft, nicht über die Instruktionen.

## Type Tags (Proposal `type-tags`, Accepted)

- Typtags vor einem Basistyp (`positive even i32`) mit einer Laufzeitprüfung an jeder Stelle, an der der Wert gespeichert oder übergeben wird. Parameter werfen `ArgumentException` (bzw. den Untertyp eines passenden BCL-ThrowIf-Helfers), Variablen `InvalidOperationException`. Die Auswertung zur Compile-Zeit ist vorerst entfernt.
- Jede `tag`-Deklaration erzeugt einen eigenen Typ Tag<Name> mit TagAttribute pro Überladung; die Bedingung steht in statischen Evaluate-Methoden. Standard-Tags sind in Socordia.Base deklariert, inkl. 
on_empty/mpty und 
ot_empty/mpty für Collections (ArrayList, Hashtable, Arrays, IList<T>, ICollection<T>, IDictionary<K, V>).
- Tags sind überladbar und generisch (`tag` not_empty<T>(value: IList<T>)); ein generisches Muster trifft auch über Basisklassen und Schnittstellen.
- Ein Tag auf T[] gilt für das Array selbst; 
on_zero i32[] wird abgelehnt.
- Rückgaben werden nicht beim 
eturn geprüft, sondern dort, wo der Wert in einen getaggten Typ übergeht.
- LSP: Tag-Vorschläge an Typpositionen, danach nur die Basistypen, die der Tag erlaubt. Syntax-Hervorhebung für `tag`.
- Belege: TypeTagTests (Konstanten, Kombinationen, Duplikate, Laufzeitverletzungen je Kontext, Collections, Array-Tags), ExtraRulesTests (Typnamen-Regel, voll qualifizierte generische Typen) und die LSP-Tests TypeTagCompletionTests.

## Enum-Member als Typ::Member (aus ROADMAP.md, Phase 38)

- [x] **Enum-Member im Rumpf (G3):** Color::Red ist als Wert, als Argument und als Rückgabe nutzbar.
- Umsetzung: CreateBinary in Utils.Values.cs liest bei :: auf einen Enum-Typ das Literal-Feld des Members. Vorher lief der Ausdruck nur über den rechten Namen und meldete „Red not found“.
- Belege: Fixture enum-member-access.scs (Wert, Argument, Rückgabe), FeatureFixtureTests mit 119 grünen Fixtures.
- Offen: Gleichheit auf Enums, siehe ROADMAP (G3b).

## Gleichheit auf Enums und Verwerfen mit `_ =` (aus ROADMAP.md, Phase 38)

- [x] **Gleichheit auf Enums (G3b):** `Color::Red == Color::Green` und `!=` vergleichen gleiche Enum-Typen. Gemischte Enum-Typen bleiben ein Fehler („No operator '==' for ...“).
  - Umsetzung: Zweig in `CreateBinary` (`Utils.Values.cs`). Der Vergleich läuft direkt über die Werte. Ein Feldzugriff auf `value__` aus einem Struct-Wert stürzte zur Laufzeit mit `NullReferenceException` ab.
  - Enum-Member (`Color::Red`) sind Literale ohne Speicher. Der Wert wird über `CreateConvert` aus dem Basistyp in den Enum-Typ gebracht, damit das Ergebnis den Enum-Typ hat und nicht `Int32`.
  - `default(Color)` ergibt die Null des Basistyps, also `0`. Das entspricht C#: Ist `0` kein deklarierter Member, ist der Wert trotzdem `0`.
  - Belege: Fixture `eenum-equality.scs`; Laufzeitprüfung: `default(Color) == Color::Red` ist `True`, `Color::Green != Color::Blue` ist `True`.
- [x] **Verwerfen mit `_ = value;`:** Der Wert wird ausgewertet und nicht gespeichert, ohne Diagnose.
  - Umsetzung: Parser (`ParseDiscard` in `Parser.Expressions.cs`) liest `_` in Ausdrucksposition als Identifier; `EmitAssignment` in `BinaryOperatorListener.cs` verwirft das Ergebnis.
  - Belege: Fixture `discard-assignment.scs`; Testsuite grün.

## `for x in <Sammlung>` über den Enumerator (aus ROADMAP.md, Phase 38)

- [x] **`for x in <Sammlung>` (G1):** Eine Schleife über eine Sammlung läuft über ihren Enumerator, wie C# `foreach`. Die Sammlung wird einmal ausgewertet.
  - Umsetzung: `ForStatementListener` (`CompileCollectionLoop`). Ein Nicht-Range-Ausdruck holt `GetEnumerator`, ruft `MoveNext` auf und setzt die Laufvariable auf `get_Current`. Ein Struct-Enumerator (`List<T>.Enumerator`) bleibt im Speicher eines Locals, damit die Aufrufe nicht auf einer Kopie laufen. Arrays gehen über `IEnumerable<T>` ihres Elementtyps.
  - `break` und `continue` laufen über dieselben Schleifenziele wie bei einem Range. Eine geschriebene Typangabe (`for x: i32 in a`) wird gegen den Elementtyp geprüft.
  - Dispose wird nicht aufgerufen, wie vereinbart.
  - Belege: Fixture `for-in-collection.scs`; Laufzeitprüfung: Array-Summe `6`, `List<i32>` mit `continue` `1`, `break` bei einem Wert `3`, verschachtelte Schleifen, Lambda-Erfassung pro Iteration.

## `extern` wie in C# (aus ROADMAP.md, Bekannte Fehler)

- [x] **`extern` ist ohne Wirkung oder bricht den Compiler ab:** `extern` bedeutet jetzt wie in C#: Die Funktion hat keinen Rumpf, ihre Implementierung liegt außerhalb des Moduls.
  - Umsetzung: Der Parser nimmt eine Signatur mit `;` als freie Funktion an (`FunctionDefinitionParser`). `CollectFunctionsListener` meldet einen Rumpf auf einer `extern`-Funktion als Fehler („An extern function cannot have a body.“) und eine fehlende Rumpf-Angabe auf einer normalen Funktion als „Function body is missing“. Der Modifier `Extern` hat im Modifier-Switch einen eigenen Fall, damit er nicht mehr mit `NotImplementedException` abbricht.
  - Member: `CollectImplementationsListener.CreateMethod` gibt einer `extern`-Methode keinen IL-Körper und meldet denselben Fehler bei einem Rumpf.
  - `CompileFunctionsStage` überspringt Methoden ohne IR-Körper. Vorher lief die Stufe nach dem gemeldeten Fehler in eine `NullReferenceException`.
  - Grenze: Eine `extern`-Funktion ohne Rumpf wird korrekt emittiert, zur Laufzeit fehlt aber die native Zuordnung. Der Aufruf scheitert mit `BadImageFormatException`, wie bei C# ohne `DllImport`. Eine Zuordnung über eine Attribute (`DllImport`-Art) gibt es noch nicht.
  - Belege: Fixture `extern-function.scs`; Fehlerfälle geprüft für freie Funktion, Member und `implement`-Block mit Rumpf sowie für eine normale Funktion ohne Rumpf.

## Ternary `c ? a : b` (aus Bootstrap-Plan G19)

- [x] **Ternary `condition ? whenTrue : whenFalse` als Wert:** Ersatz für den Ausdrucks-`if`, der nicht geparst wird (G19). Es wird nur der gewählte Zweig ausgewertet.
  - Umsetzung: Parser (`ParseTernary`, `IsTernaryAhead` in `Expression.cs`) mit Lookahead, weil `?` auch der Postfix-Operator von `hello?` ist. Ein `?` gilt nur als Ternary, wenn zwei Werte mit `:` dazwischen folgen. Die Codegenerierung (`CreateTernary` in `Utils.Values.cs`) verzweigt auf zwei Blöcke, die in einen gemeinsamen Speicherplatz schreiben.
  - Ohne Zieltyp ist der Typ der `whenTrue`-Seite maßgeblich. Der Probe-Block bekommt einen Terminator, damit der IR-Verifier ihn akzeptiert.
  - Belege: Fixture `ternary.scs` (u. a. verschachtelt und mit Vergleich als Bedingung); Fixture-Suite grün.

## Attribute-Klassen (aus Bootstrap-Plan G9)

- [x] **Attribute mit eigener Klasse (G9):** `@MyAttr("x")` mit einer eigenen Klasse aus derselben Compilation funktioniert auch dann, wenn die Klasse weiter unten steht. Attributeen werden nach den Konstruktoren geschrieben. `@AttributeUsage(AttributeTargets::Class)` schreibt den Rohwert des Enum-Members.
  - Belege: Fixture `attribute-classes.scs`, Tests `Attribute_OfAClassDeclaredLater_IsWritten` und `Attribute_WithAnEnumConstant_WritesTheRawValue`.

## Statische Felder (aus Bootstrap-Plan G16)

- [x] **Statische Felder (G16):** `static let Names: string[] = [...]` wird im statischen Konstruktor des Typs gesetzt, und der Zugriff `T::Names` liest das statische Feld ohne Instanz.
  - Belege: Fixture `static-field.scs`, Test `StaticField_IsReadThroughItsType`.

## Statische Methoden und Properties (Phase 40)

- [x] **Statische Member aus Mixins und `implement`:** Ein `static` Member in einem Mixin wird als statisches Member des Ziels emittiert. Statische Properties bekommen statische Zugriffsaccessoren (`get_`/`set_` ohne Empfänger) und ein statisches Backing-Feld; gelesen und geschrieben werden sie über `Typ::Prop` sowie innerhalb des Typs als bloßer Name, auch mit zusammengesetzter Zuweisung (`+=`).
  - Fremde `implement`-Blöcke legen statische Member im Holder ab: statische Methoden und Property-Zugriffe haben keinen Empfänger und keine `ExtensionAttribute`-Markierung, während Instanz-Extension-Methoden ihren Empfänger behalten. Fremde Properties brauchen Accessor-Rümpfe, weil das Ziel keine Backing-Felder aufnehmen kann.
  - Umsetzung: `CollectImplementationsListener` emittiert statische Member und Accessoren, `ExtensionMethods` führt sie in `OwnStaticMembers`, `Utils.FindStaticGetter`/`FindStaticSetter` und `BinaryOperatorListener` bedienen die statischen Zugriffe.
  - Belege: Fixtures `static-properties.scs`, `static-mixins.scs`, `static-extension.scs`; Tests `PropertyTests.StaticProperty_*`, `MixinTests.StaticMembers_BecomeStaticMembersOfTheType`, `ExtensionMethodTests.ForeignStaticMembers_AreStaticWithoutReceiver`.

## Extension-Methoden auf Fremdtypen (aus Bootstrap-Plan G6 und G15)

- [x] **`implement` auf einem Typ einer anderen Assembly erzeugt Extension-Methoden:** Der Block schreibt statische Methoden in eine Holder-Klasse der eigenen Assembly (`StringExtensions`, `ValueTuple2Extensions`), die wie in C# mit `ExtensionAttribute` markiert ist. Der Empfänger ist der erste Parameter, `self` ist ein gewöhnlicher Parameter.
  - Umsetzung: `CollectImplementationsListener.EmitExtensions` mit Holder je Ziel und Namespace. Ein Name in den Typargumenten des Ziels, der kein Typ ist, wird Typparameter der Methode, auch verschachtelt (`ValueTuple<T1, ValueTuple<T8>>`). Die Anzahl der Typargumente muss zum Ziel passen.
  - Vorher: Der Block wurde übersetzt, aber nichts ausgegeben (siehe Korrektur bei #196).
  - Proposal: [extension-methods](../../Proposals/1.0/functions/extension-methods.md).
- [x] **Aufrufe finden Extensions:** `value.Name(args)` fällt auf Extensions zurück, wenn der Typ kein passendes Mitglied hat, auch auf Arrays und für statische Klassen aus referenzierten Assemblies wie `System.Linq.Enumerable`. Ein Instanzmember hat immer Vorrang.
  - Umsetzung: `ExtensionMethods` (Suche, Typparameter aus dem Empfänger binden), `CallExpressionListener.CreateExtensionCall`. `IEnumerable<T>` wird gegen `List<T>`, andere Implementierer und Arrays inferiert (`ImplicitTypeCastTable.IsArraySequence`).
  - `System.Linq` ist wie `System` standardmäßig geladen. `System.Runtime.Numerics` kommt dazu, damit `BigInteger` ohne `--reference` auflösbar ist.
- [x] **Generische Operatoren auf generischen Fremdtypen:** Ein `operator func add(lhs: List<T>, rhs: T)` in einem `implement System.Collections.Generic.List<T>` bindet `T` aus den Operanden (`SpecializeForOperands`). Jeder Operand muss genau dem Parameter entsprechen, ohne implizite Umwandlung.
  - Tests: `GenericOperator_OfAGenericForeignType_BindsItsTypeParameters`.
- [x] **Import-Filter und Mehrdeutigkeit für Operatoren:** Binäre und unäre Operatoren übergeben den AST-Knoten an `TryGetOperatorAt`, so gilt die Import-Regel wie bei Methoden. Passen zwei Operatoren, ist es ein Fehler `Ambiguous operator`.
  - Tests: `Operator_OfAModuleThatIsNotImported_IsNotInScope`, `Operator_OfAModuleThatIsImported_IsUsed`, `Operator_FittingTwoImportedModules_IsAmbiguous`.
- [x] **LSP-Completion für Extension-Methoden:** Ein Receiver eines Fremdtyps bietet die Funktionen der `implement`-Blöcke auf diesem Typ als Methoden an (`MemberCompletion.ForeignTypeMembers`). Der Vergleich nutzt den letzten Namensteil des Ziels, sodass `System.Text.StringBuilder` zu `StringBuilder` passt.
  - Test: `ExtensionMemberCompletionTests` im Repo VSCode-Extension.
- [x] **Auch `let (a, b) = …`, `for x in …` und Operatoren nutzen Extensions:** `DeconstructionListener` sucht ein Extension-`Deconstruct`, `ForStatementListener` ein Extension-`GetEnumerator`, `OperatorOverloadingHelpers.TryGetOperator` Operatoren, die ein `implement` auf einem Fremdtyp ergänzt. Ein Operator-Extension wird nach den Operandentypen gefunden, auch mit einem Primitiv links.
  - Neu in `OperatorNames`: `less_than`, `greater_than`, `less_equal`, `greater_equal`, damit ein Vergleichsoperator überhaupt deklariert werden kann.
- [x] **`Deconstruct` für Tupel (G15):** `Socordia.Base/Extensions/Tuples.scs` liefert es für `System.ValueTuple` und `System.Tuple` mit 2 bis 8 Elementen. Bei 8 Elementen liegt das letzte in `Rest.Item1`.
- [x] **Gemischte `BigInteger`-Operatoren:** `Socordia.Base/Extensions/BigInteger.scs` ergänzt `+ - * /` und `== != < > <= >=` mit `i32` und `i64`, auf beiden Seiten. `BigInteger` untereinander nutzt die Operatoren des Typs.
- [x] **Modulo `%` als Binäroperator:** `a % b` und `x % 2 == 0` laufen, auch in einem Lambda. `%` bleibt Postfix-Prozent (`50%`), wenn kein Wert folgt: `Expression.IsBinaryPercent` liest den Operanden vorab und stellt die Position wieder her. `CreateBinary` wählt `FRem` für Gleitkomma, `URem` für vorzeichenlose und `SRem` für übrige Ganzzahlen.
- Belege: Fixtures `extension-methods`, `extension-methods-linq`, `extension-operators-enumerator`, `modulo` und `tuple-deconstruction`, dazu `ExtensionMethodTests`. `CompilerCompatibility.Tests` hat weiter dieselben 40 Fehler wie vor der Änderung (Mixins, Felder, Interfaces), `TestProject1` dieselben 2.
- [x] **Modulo `%` auf eigenen Typen:** Ein `operator func mod(lhs: <Typ>, rhs: <Typ>) -> <Ergebnis>` wird gefunden, wenn der rechte Operand der eigene Typ ist (`9 % duration`). Es wird als `op_Modulus` ausgegeben. Ganzzahlen behalten den eingebauten Rest.
  - Umsetzung: `OperatorOverloadingHelpers.TryGetOperatorAt` prüft nach dem linken Typ auch den rechten Typ, wenn links ein Grundtyp steht. Die Vorabsuche in `Expression.IsBinaryPercent` und `Expression.IsTernaryAhead` verwirft ihre Meldungen wieder, damit `50%;` keinen Parserfehler auslöst. Ein eingebautes postfix `%` lowert `x%` als `x / 100`.
  - Belege: Fixture `modulo-operator` und zwei Tests in `OperatorOverloadingTests`.
## Shifts, Potenz, Bit-Operatoren und breite Zahlen-Suffixe (aus Bootstrap-Plan G4)

- [x] **`<<` und `>>`:** Shifts auf Ganzzahlen. Das Ergebnis hat den Typ der linken Seite, die Anzahl ist ein `i32`; eine breitere Anzahl ist ein Fehler. `>>` erhält bei vorzeichenbehafteten Werten das Vorzeichen und füllt vorzeichenlose mit Nullen.
  - Umsetzung: Der Lexer liest weiter zwei einzelne `<` oder `>`, weil `List<List<i32>>` mit zwei `>` schließt. `Expression.ShiftAt` fügt zwei direkt aufeinanderfolgende zusammen, `BinaryOpPrecedences.Shift` liegt zwischen Addition und Vergleich. `Parser.ParseNumber` liest `<` nach einer Zahl nicht mehr als Einheit, wenn ein zweites `<` direkt folgt (`1 << 2`). `Utils.CreateShift` wählt `Shl`, `Shra` oder `Shrl`.
  - Überladbar mit `left_shift` und `right_shift` (`op_LeftShift`, `op_RightShift`). Der Operator-Typ wird vor dem eingebauten Shift gefragt, daher nutzt `BigInteger` seine eigenen.
- [x] **`**`:** Auf Gleitkommazahlen `Math.Pow` mit Ergebnis `f64`. Auf `i32` und `i64` die exakte Ganzzahl-Potenz `IntegerPower` der Runtime (Quadrieren und Multiplizieren, kein Umweg über `double`), Typ der Basis, Überlauf wie bei `*`, negativer Exponent als Laufzeitfehler. Überladbar mit `power` (`op_Exponentiation`).
  - Die Operanden werden dafür nicht auf einen gemeinsamen Typ gebracht, sonst würde der `i32`-Exponent zu `i64` erweitert und die Überladung `Pow(long, int)` nicht mehr passen.
- [x] **`&`, `|` und `^` auf Ganzzahlen und `bool`:** zwei Operanden desselben Typs. Vorher „Unsupported binary operator“. Offen bleibt `~` auf Zahlentypen (Emitter-Fehler).
- [x] **Suffix `l` und Zahlen über `i32`:** `4000000000l` und `18446744073709551615ul`. Ziffern, die nicht in einen `i32` passen, werden bei direkt folgendem Suffix als `ulong` gehalten und gegen den Zieltyp geprüft; ohne Suffix bleibt „does not fit an i32“.
- Belege: Fixtures `shift-power-operators` und `literal-suffix-wide`, Tests in `ExtensionMethodTests`. `CompilerCompatibility.Tests` hat weiter dieselben 40 Fehler wie vor der Änderung, `TestProject1` dieselben 2.
- Proposal: [bit-and-power-operators](../../Proposals/1.0/operators/bit-and-power-operators.md); `numeric-literal-suffixes` und `operator-overloading` unter `1.0/` sind angepasst.
- Offen: `**` auf `u32`, `u64` und kleineren Typen, zusammengesetzte Formen (`<<=`, `**=`), Formatter und Semantic Tokens für `<<` und `>>` als ein Operator.

- [x] **`~` auf Ganzzahlen:** Das bitweise Nicht. Vorher scheiterte `~a` im Emitter mit „Operation is not valid due to the current state of the object“, weil `CreateUnary` für `~` keinen Fall hatte. Jetzt wird `~` auf `UnaryOp.Not` abgebildet und behält den Typ des Operanden (`~5` als `i32` ist `-6`, als `u8` ist `250`). Ein Typ mit `bitwise_not` wird zuerst gefragt, wie bei den übrigen Operatoren. `!` auf `bool` bleibt unverändert.
  - Belege: Fixture `bitwise-not.scs`, Tests `BitwiseNot_*` und `LogicalNot_OfABool_StaysABool` in `ExtensionMethodTests`.

## Exceptions: `throw` mit jedem Typ, `catch` und `finally` (aus Bootstrap-Plan G7 und G8)

- [x] **`throw` nimmt jeden Exception-Typ:** `throw ArgumentException::new("x")`, `throw AppError::new()` mit einer eigenen Klasse, die von `Exception` erbt. Der Typ muss von `System.Exception` abgeleitet sein, sonst meldet der Compiler „Only a type that derives from System.Exception can be thrown“.
  - **Änderung:** Ein String wird nicht mehr in eine `System.Exception` verpackt. `throw "x"` ist ein Fehler; die Schreibweise ist `throw Exception::new("x")`. Betroffen waren sechs Fixtures, das Standardmakro `assert` in `Socordia.Base/Macros/System.scs` (wirft jetzt `System.Exception::new($message)`) und die Lern-Doku `macros.md`.
- [x] **`try`, `catch (e: Typ)` und `finally` laufen:** Vorher hatte `try` keinen Listener, der Rumpf wurde als gewöhnlicher Block übersetzt, und ein `catch` lief nie.
  - Umsetzung: `TryStatementListener` baut geschützte Bereiche mit Cilicas `GuardInst` (`Catch`, `Finally`), `LeaveInst` und `ResumeInst`. Die Form wurde an der IL eines C#-Compilers abgelesen: Der `finally`-Guard liegt in einem eigenen Block vor den `catch`-Guards, der Rumpf und jeder Handler verlassen ihren Bereich über einen Join-Block, und der `finally`-Handler endet mit `resume`.
  - Die Variable des `catch` hat den Typ ihrer Klausel und gilt nur im Handler. Eine Klausel fängt ihren Typ und alle abgeleiteten; die erste passende gewinnt. Ein Typ, der nicht von `Exception` erbt, oder ein unbekannter Name wird einmal gemeldet; ein `try` ohne `catch` und `finally` ebenfalls.
- [x] **`return`, `break` und `continue` in `try` (G8):** Ein `return` legt den Wert in einen Slot und verlässt die Bereiche in einen gemeinsamen Rückgabeblock (`TryState.Return`), `break` und `continue` springen mit `leave` zur Schleife (`TryState.JumpTo`, mit der Tiefe der Try-Statements beim Schleifenbeginn in `LoopBranches.TryDepth`). Der `finally`-Block läuft dabei jeweils vorher. Aus einem `catch`-Handler heraus geht der Sprung über einen Zwischenblock, wie ihn der C#-Compiler schreibt.
  - Damit läuft auch `defer` mit vorzeitigem `return` und bei einer Ausnahme. `BodyCompilation.IsTerminated` kennt `leave` und `resume`.
- [x] **`catch` mit `when`-Filter (12.3):** `catch (e: Exception) when (e.Message == "retry")` filtert einen Handler mit einem `bool`-Ausdruck. Die Auswertung erfolgt in Quellreihenfolge: Erst muss der Typ passen, dann wird der Filter einmal mit der Exception-Variable im Gültigkeitsbereich ausgewertet. Bei `false` oder einer Ausnahme im Filter sucht die CLR mit der ursprünglichen Exception weiter.
  - Umsetzung: Der Parser erfasst den optionalen Filter als viertes Kind von `CatchStatement`. `TryStatementListener` emittiert echte CLR-Filterregionen (`filter`/`endfilter`) mit expliziter Typprüfung, `CompileFilter`, `ResumeInst` für Treffer und Nicht-Treffer und denselben `leave`-Zielen wie die geschützten Bereiche. `UnreachableCodeAnalyzer` besucht den Filter. Nicht-`bool`-Filter und fehlende Klammern werden diagnostiziert; ein früherer ungefilterter Handler macht denselben/lateren Typ unerreichbar, ein gefilterter nicht.
  - Belege: Fixture `Fixtures/Features/catch-when.scs` und Funktionen in `Fixtures/Statements/exceptions.scs`; Laufzeit-, Diagnose-, Metadaten- und Parser-Tests in `ExtensionMethodTests`, `TryStatementTests`; LSP-Tests in `CatchFilterCompletionTests` (`when`-Vervollständigung und Exception-Variable im Filter). `CompilerCompatibility.Tests` hat weiterhin die bekannten, von dieser Änderung unabhängigen Fehler.
- Belege: Fixture `exceptions.scs` und `try-throw.scs`, Tests in `ExtensionMethodTests` (gefangene Typen und Reihenfolge der Klauseln, eigene Klasse, Variable im Handler, `finally` mit und ohne `catch`, `return` im Rumpf und im Handler, nicht gefangene Ausnahme, `break`/`continue`, verschachtelte `try`, abgelehnte Werte). `CompilerCompatibility.Tests` hat weiter dieselben 40 Fehler wie vor der Änderung, `TestProject1` dieselben 2.
- Proposal: [exceptions](../../Proposals/1.0/control-flow/exceptions.md), [catch-with-when-filter](../../Proposals/1.0/control-flow/catch-with-when-filter.md).
- Offen: `throw;` zum erneuten Werfen (wird nicht geparst), `return` innerhalb eines `finally`-Blocks (IR-Prüfung scheitert), ein `catch` ohne Typ.

## `obj` als Zieltyp (aus Bootstrap-Plan G10)

- [x] **Referenz nach `obj`:** `let o: obj = "a"` meldete „Type mismatch: declared 'obj' but value is 'String'“, weil `ImplicitTypeCastTable` nur Werttypen nach `obj` boxte. Jetzt passt jede Referenz nach `obj`, auch ein `string` (ein Primitiv, kein `TypeDef`), eine Klasse, ein Interface oder ein Array. Der Laufzeittyp bleibt erhalten. Die Umwandlung ist in `ConvertTo` nicht nötig, weil die IR eine Referenz ohne Instruktion als `obj` akzeptiert.
  - Ein Werttyp geht weiter nur über eine Box; die Regel dafür ist unverändert.
  - Belege: Fixture `object-assignment.scs`, Tests `Object_AcceptsAString_AndKeepsItsText`, `Object_AcceptsANumber_AsABox` und `Object_AcceptsAClass_KeepingItsType` in `ExtensionMethodTests`. `CompilerCompatibility.Tests` hat weiter dieselben 40 Fehler wie vor der Änderung, `TestProject1` dieselben 2.

## Extension-Methoden: Sichtbarkeit, Primitive und statische Aufrufe (aus Bootstrap-Plan G6)

- [x] **Sichtbarkeit über `import`:** Eine Extension-Methode ist nur in einem Dokument sichtbar, dessen Namespace den Holder importiert, der im Dokument selbst liegt, oder der als Referenz angegeben ist. Gilt für `value.Name(...)`, `for x in value` und `let (a, b) = value`. Ohne Import meldet der Compiler `No matching member '<Name>' on '<Typ>'`.
  - `Socordia.Base.Extensions` ist ein Standard-Import (`DriverSettings.DefaultImports`), damit die Tuple-Extensions ohne `import` gelten.
- [x] **Mehrdeutigkeit ist ein Fehler:** Passen zwei sichtbare Extensions gleich gut, meldet der Compiler `Ambiguous extension method '<Name>': <A> and <B> both fit`, statt still die erste zu nehmen.
- [x] **`implement` auf einem Primitiv:** `implement i32 { func Doubled() -> i32 { ... } }` legt den Holder `i32Extensions` im Namespace des Dokuments an, `x.Doubled()` läuft auf einem `i32`. Ein Primitiv hat keine Typdefinition, deshalb wird der Holder nach dem Namen im Quelltext benannt.
- [x] **Statischer Aufruf `Type::Name(value)`:** Hat der Typ keine statische Methode dieses Namens, wird eine Extension mit dem Typ als Empfänger gesucht und der Wert als erstes Argument übergeben (`string::Shout("ab")` ergibt `AB`). Vorher stürzte der Aufruf mit „Operation is not valid due to the current state of the object“ ab, weil `Methods` auf einem Primitiv nicht gelesen werden kann.
- Belege: Fixtures `primitive-extensions.scs` und `static-extension-call.scs`, Tests `Implement_OnAPrimitive_IsCalledLikeAMember`, `StaticCall_OfAnExtensionThroughTheType_PassesTheValueAsReceiver`, `Extension_WithoutAnImport_IsNotFound` und `Extension_WhenTwoFit_IsAnAmbiguityError` in `ExtensionMethodTests`. `CompilerCompatibility.Tests` hat weiter dieselben 40 Fehler wie vor der Änderung, `TestProject1` dieselben 2.

## Phase 34 – `yield return` mit generierter Zustandsmaschine (aus ROADMAP.md)

- [x] **Syntax und Feature-Gating:** `yield` ist ein Schlüsselwort; der Parser erzeugt `YieldStatement` für `yield return <wert>;` und `yield break;`. `yield return` ohne Wert wird mit einer eigenen Diagnose abgelehnt. Das Feature `yield return` ist an Sprachstufe 3 und Target-Framework `net10.0` gebunden (`LanguageFeatures.Yield`).
- [x] **Semantik und Diagnosen:** Funktionen mit `yield` werden als Iteratoren analysiert. Unterstützt werden freie Funktionen, Instanzmethoden, generische Funktionen, generische Instanzmethoden und Iteratoren in generischen deklarierenden Typen mit Rückgabetyp `IEnumerable<T>`, `IEnumerator<T>`, `IEnumerable` oder `IEnumerator`. Abgelehnt werden ungültige Rückgabetypen, `yield` außerhalb von Iteratoren (z. B. in Lambdas), `return` in Iteratoren, fehlende Werte, falsche Elementtypen, `out`-/Byref-Parameter, `yield` in `catch` oder `finally`, `await` in `finally` sowie ungültige Kombinationen von `async`, Rückgabetyp und `yield`.
- [x] **Zustandsmaschine:** Der Compiler generiert einen Enumerator-/Iteratortyp mit Zustandsfeld, `MoveNext`, `Current`, `Dispose`, `GetEnumerator` und expliziter nicht-generischer Implementierung. Der Rumpf startet erst bei der Enumeration; lokale Variablen und Parameter über Suspensionspunkte werden in Felder gehoben; Schleifen, Verzweigungen, mehrere Iteratoren und verschachtelte Iteratoren funktionieren. `yield break` beendet mit `MoveNext == false`. Bei Instanzmethoden wird der Empfänger Teil der Zustandsmaschine; generische Iteratoren erhalten eine generische Zustandsmaschine mit denselben Typparametern und Constraints, und Elementtypen sowie Empfänger-/Parametertypen werden auf die Zustandsmaschinenparameter abgebildet. `yield` in `try` mit `catch`/`finally` und `defer` erhält das Aufräumen über Suspensionspunkte hinweg: `finally` läuft bei Abschluss, `yield break`, Ausnahme oder `Dispose`/`DisposeAsync` einmal und nicht bei jedem `yield`; `yield` in `catch` oder `finally` bleibt abgelehnt. Async-Iteratoren unterstützen dasselbe ohne `await` in `finally`.
- [x] **Werkzeuge:** LSP-Completion bietet `yield` in Funktionsrümpfen an (nicht auf Root-Ebene); Hover erklärt `yield return` und `yield break`, Semantic Tokens färben `yield` als Schlüsselwort, und die VS-Code-Grammatik färbt `yield` als Schlüsselwort. Debug-Builds enthalten PDB-Sequenzpunkte an den `yield`-Zeilen.
- Belege: Fixtures `Fixtures/Features/yield-return.scs`, `Fixtures/Features/yield-instance.scs`, `Fixtures/Features/yield-generic.scs`, `Fixtures/Features/yield-try-finally.scs`, `Fixtures/Features/yield-try-catch.scs`, `Fixtures/Features/yield-defer.scs` und `Fixtures/Features/async-iterator-try.scs`, Fehler-Fixtures `Fixtures/Errors/yield-*.scs` und `Fixtures/Errors/async-iterator-await-in-finally.scs`, Tests `YieldReturnTests` (40 Tests: Enumeration mit `foreach`, manuelles `MoveNext`, `yield break`, nicht-generische Boxing-, frische Enumeration, verschachtelte Schleifen, Bedingungen, String-Elemente, Lazy-Start, Ausnahmen, `try`/`catch`/`finally`/`defer`, `Dispose`, Instanzmethoden, generische freie Funktionen/Methoden mit Constraints und generische deklarierende Typen, Sprachversion-/Target-Gating und alle Diagnosen), `AsyncIteratorTests` sowie `LSP.Tests.YieldKeywordCompletionTests`, `LSP.Tests.YieldHoverTests` und `LSP.Tests.SemanticTokensTests`.

## SOC035 – CancellationToken-Überladung bevorzugen

- **Diagnose:** `SOC035` (Default `warning`, Kategorie `Usage`, Built-in) meldet in einer `async`-Funktion mit einem `CancellationToken`-Parameter einen Aufruf einer Funktion, die auch eine Überladung mit einem `CancellationToken` als letztem Parameter hat, wenn der Aufruf den Token nicht übergibt. Vorbild ist CA2016 in C#: Die vorhandene `CancellationToken`-Überladung soll bevorzugt und der Token weitergereicht werden. Akzeptiert werden freie Funktionen und Methoden des umgebenden Typs (`self.M()`, `Typ::M()`), auch über mehrere Dateien; bei Methoden auf Variablen wird der Empfängertyp aus Parameter-, lokalen oder Felddeklarationen gelesen. Die Diagnose unterbleibt, wenn der Aufruf den Token bereits übergibt, wenn die umgebende Funktion nicht `async` ist, keinen Token-Parameter hat oder keine passende Überladung mit gleichen führenden Parametertypen existiert.
- **Quickfix:** `PreferCancellationTokenOverloadCodeFix` (Repo VSCode-Extension) hängt den Token-Parameter der umgebenden `async`-Funktion an den Aufruf an: `Load("a")` wird zu `Load("a", cancellationToken)`, `Ping()` zu `Ping(cancellationToken)`. Der Analyzer ist in `BuiltIn.All` und der Fix in `AnalyzerRegistry` registriert; `Source/docs/example.editorconfig` listet `SOC035`.
- **Tests:** `PreferCancellationTokenOverloadTests` in `VSCode-Extension/LSP.Tests` (Diagnose, alle Negativfälle, Methodenaufrufe und Quickfix) und `AnalyzerRunnerTests.PreferCancellationTokenOverload_ReportsBuiltInSOC035Warning` (Build-Warnung).

## Phase 36 – Pipeline-Operator (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Syntax und Lowering:** `|>` ist ein Binäroperator; `PipeLowerer` setzt den linken Ausdruck als erstes Argument des Aufrufs auf der rechten Seite ein und läuft vor der Validierung. `x |> f() |> g(y)` wird zu `g(f(x), y)`. Die rechte Seite darf ein freier Aufruf, ein Methodenaufruf (`x |> receiver.Method(y)` wird zu `receiver.Method(x, y)`) oder ein statischer Aufruf (`Type::Method(y)`) sein; alles andere meldet `The right side of '|>' must be a function call`.
- [x] **Typprüfung:** Der linke Ausdruck wird als erstes Argument gegen den ersten Parameter geprüft; eine fehlende Überladung meldet einen gewöhnlichen Aufruffehler.
- [x] **LSP:** Hover und Definition auf der rechten Seite des Operators funktionieren wie bei normalen Aufrufen (`PipelineNavigationTests` in `VSCode-Extension/LSP.Tests`).
- [x] **Formatter:** Standardmäßig steht jeder Schritt einer Pipeline in einer eigenen Zeile, die Schritte nach dem ersten eine Ebene tiefer; `socordia_pipe_style` (`multiline`/`inline`) wählt das Verhalten.
- Belege: Fixture `Fixtures/Features/pipeline-operator.scs` (einfache Kette, verschachtelte Schreibweise, Klammern, gemischte Kette mit Methodenaufruf), Fehler-Fixture `Fixtures/Errors/pipeline-type-mismatch.scs`, Tests `PipelineOperatorTests`, `PipelineNavigationTests` und `DocumentFormattingTests`.
- Proposal: [pipeline-operator](../../Proposals/1.0/operators/pipeline-operator.md).

## Phase 24 – scc-CLI ausbauen (aus ROADMAP.md)

- **Befehle:** `scc build <Dateien>`, `scc check <Dateien>`, `scc format <Dateien> [--check]` und
  `scc doc <Dateien> [--format xml|html] --output <Pfad>` sind ergänzt. Aufrufe ohne Unterbefehl und mit den bisherigen
  Optionen laufen unverändert über den Legacy-Parser und behalten ihre Exit-Codes; die MSBuild-Task ruft den Compiler
  weiterhin direkt auf.
- **Hilfe und Version:** `scc --version` gibt die Paketversion aus, `scc --help` listet die Befehle, und
  `scc <Befehl> --help` schreibt die befehlsspezifische Hilfe nach stdout, ohne Quelldateien zu lesen.
- **Diagnosen und Exit-Codes:** `build`, `check` und `doc` nutzen den gemeinsamen Pfad in `CompilationCommand` und
  `DiagnosticJson`. Bei `--error-format json` steht genau ein JSON-Dokument mit `schemaVersion`, optionaler Diagnose-ID
  `id`, Schweregrad, Text und optionaler Datei/Spanne (1-basiert, Ende exklusiv als `endLine`/`endColumn`) auf stdout;
  Status- und Debug-Ausgaben gehen dabei nach stderr. Textdiagnosen stehen auf stderr. Die neuen Befehle liefern `0`
  bei Erfolg, `1` bei Prüf-/Buildfehlern oder Formatabweichung und `2` bei ungültigem Aufruf; Warnungen allein sind
  Erfolg, sofern sie nicht über `--warn-as-error`/`--treat-warnings-as-errors` hochgestuft sind.
- **`check`:** Setzt `CheckOnly` und durchläuft dieselben Stufen wie `build` (inklusive Funktionsrümpfen, Constraints und
  Analyzern), schreibt aber weder DLL noch PDB noch XML.
- **`format`:** Nutzt denselben `Formatter` und dieselben `.editorconfig`-Optionen wie der LSP
  (`EditorConfigOptionsProvider`/`EditorFormattingOptions`), schreibt nur geänderte Dateien, nennt bei `--check` die
  Dateien ohne zu schreiben und überschreibt Dateien mit Syntaxfehlern nicht.
- **`doc`:** Schreibt standardmäßig das XML-Dokumentationsformat aus Phase 19 an `--output` oder mit `--format html`
  statische API-Seiten (`index.html` plus eine Seite je Member) in das Ausgabeverzeichnis. `DocumentationStage` nutzt
  denselben XML-Writer weiter; `--library` wird über die gemeinsamen Einstellungen unterstützt. Fehlerhafte Quellen
  erzeugen keine Ausgabe.
- **Tests:** `CompilerCompatibility.Tests.Phase24CommandTests` deckt Version/Hilfe, ungültige Aufrufe, JSON-Purity mit
  ID und Endposition, Exit-Codes bei Warnungen, `check`/`build`-Parität ohne Ausgabe, `.editorconfig`-Formatierung sowie
  XML/HTML-Dokumentation und Fehlerfälle ab. Die bestehenden Tests `CheckCommandTests`, `FormatCommandTests` und
  `DocumentationFileTests` bleiben grün.

## Varianz bei Generics (`in`/`out`) (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Syntax und Metadaten:** Interface-Typparameter akzeptieren führend `out` (kovariant) oder `in` (kontravariant); der Parser hält die Varianzen je Parameter in den Deklarationen und Signaturen fest. `out T` wird als `GenericParameterAttributes.Covariant`, `in T` als `Contravariant` in die CLR-Metadaten geschrieben, sodass die Laufzeit die Konvertierung trägt. Variance an Klassen, Strukturen, Mixins, freien Funktionen und Methoden meldet `Variance modifier '<out|in>' is only allowed on interface type parameters`.
- [x] **Prüfung der Verwendung:** Ein kovarianter Parameter darf nur in Ausgabepositionen (Rückgabetypen, Basisschnittstellen), ein kontravarianter nur in Eingabepositionen (Parametern) vorkommen; verschachtelte Generics berücksichtigen die Varianz des äußeren Typs, ein invarianter Typparameter oder eine Array-/Byref-/zusammengesetzte Verwendung ist unzulässig. Die Diagnosen lauten `Invalid variance: type parameter 'T' is covariant and is used in an input position`, `... contravariant and is used in an output position` und `... is used inside an invariant type`.
- [x] **Konvertierungen:** `ImplicitTypeCastTable` prüft bei gleicher generischer Definition die Typargumente anhand der Varianz (rekursiv mit Schutz vor Zyklen): `out` erlaubt `I<Abgeleitet>` nach `I<Basis>`, `in` umgekehrt; Werttypen bleiben variant unverändert. Die Regel gilt auch für importierte BCL-Schnittstellen wie `List<string>` nach `IEnumerable<obj>` sowie für kovariante Sequenz-Arrays.
- Belege: Fixture `Fixtures/Features/generic-variance.scs` (Kovarianz, Kontravarianz, BCL-Kovarianz), Fehler-Fixtures `Fixtures/Errors/variance-covariant-input.scs`, `variance-contravariant-output.scs`, `variance-class.scs`, `variance-mixin.scs` und `variance-invariant-nested.scs`, Tests `GenericVarianceTests` (Metadaten, Laufzeit-Konvertierungen, BCL-Kovarianz und alle Diagnosen).
- Umfang: Mehrdeutigkeiten und Delegaten sind nicht Teil dieser Änderung; generische Delegaten werden weiterhin nicht geparst.

## Statische Interface-Verträge (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Deklaration und Metadaten:** Interfaces unterstützen `static abstract func`-Member. Sie werden als `public static virtual abstract` mit `HideBySig` und ohne `NewSlot` emittiert; statische Implementierungen sind `public static` ohne virtuelle Flags. Eine statische Interface-Methode muss `abstract` sein und darf keinen Rumpf haben; `static abstract` außerhalb eines Interfaces meldet `A static abstract member can only be declared in an interface`. Das Feature ist an Sprachversion 3 und `net7.0` gebunden.
- [x] **Implementierung und Dispatch:** Implementierende Typen werden gegen die vollständig aufgelöste Signatur geprüft, inklusive generischer Interfaces und geerbter Verträge. Die Umsetzung wird als `MethodImpl` registriert. Fehlende Member, abweichende Signaturen und gleichnamige Instanzmethoden ergeben gezielte Diagnosen. Aufrufe wie `T::Member(...)` funktionieren positionell und mit benannten Argumenten, auch für generische statische Methoden; Aufrufe ohne passenden Constraint, mit falscher Überladung oder direkt auf einem Interface werden abgelehnt.
- [x] **C#-Interop:** C# und Socordia deklarieren und konsumieren denselben statischen Vertrag in beide Richtungen.
- Belege: Fixture `Fixtures/Features/static-abstract-interface.scs`, Referenz-Fixture `Fixtures/Reference/static-abstract-interface-csharp.scs` mit `CSharpSource/Source.cs` und Test `StaticAbstractInterfaceTests` (Metadaten, Laufzeitwerte, Diagnosen, Feature-Gating und C#-Interop).
- Proposal: [static-abstract-interface-members](../../Proposals/1.0/types/static-abstract-interface-members.md).

## 12.14 – Spread in Collection-Literalen (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Syntax und Parser:** `..quelle` ist am Anfang eines Listeneintrags eines Collection-Literals ein Spread und wird als eigener AST-Knoten (`SpreadExpression`) abgebildet. `1..4` bleibt eine Range; in `[..(1..4)]` ist die geklammerte Range die Quelle des äußeren Spreads. Makros lehnen eine Expansion mit Spread ab.
- [x] **Codegenerierung und Laufzeit:** Das Ergebnis ist ein materialisiertes Array. Einträge werden von links nach rechts ausgewertet; jede Spread-Quelle wird genau einmal ausgewertet und vollständig enumeriert, bevor der nächste Eintrag folgt. Leere Quellen fügen nichts ein, und Enumeratoren werden auch bei Ausnahmen freigegeben. Unterstützt werden Arrays und `IEnumerable<T>` als Quellen; der Ziel-Elementtyp wird über die normalen impliziten Konvertierungen geprüft, und ohne Zieltyp wird er aus Einzelwerten und Spread-Elementtypen bestimmt.
- [x] **Diagnosen:** Mehrdimensionale Arrays, asynchrone Quellen, Nicht-Sequenzen, inkompatible Elementtypen und gemischte abgeleitete Elementtypen ohne explizite Typangabe werden am Spread-Eintrag gemeldet.
- [x] **LSP:** Nach `..` ordnet der LSP den Kontext als `SpreadSource` ein und filtert sichtbare Deklarationen sowie Bibliotheksfunktionen nach dem erwarteten Sequenztyp. Ohne Zieltyp werden nur Sequenzen angeboten. Normal geschriebene Ranges und innere Ranges werden nicht als Spread-Kontext umgedeutet.
- Belege: Fixture `Fixtures/Features/spread-collection.scs`, Tests `SpreadCollectionTests` (8 Tests: Reihenfolge, einmalige und vollständige Enumeration, leere Quellen, gemischte Einträge, implizite Konvertierung und Enumerator-Freigabe), `SpreadCollectionErrorTests` (6 Diagnosetests), `SpreadParserTests` (7 Tests) und `LSP.Tests.SpreadCompletionTests` (9 Tests).

## Mixin-`$doc`-Kommentare und generierte Dokumentation

- [x] **`$doc`:** `$doc("…")` vor einem generierten Member erzeugt einen `///`-Dokumentationskommentar. Platzhalter, Transforms, Loop-Werte und Mixin-Parameter werden darin expandiert; reiner Text wird escaped in `<summary>` gesetzt, vorhandenes XML bleibt unverändert, mehrzeilige Inhalte erhalten pro Zeile ein `///`-Präfix.
- [x] **Mixin-Beschreibung:** Ein `///`-Kommentar an der Mixin-Deklaration dokumentiert alle generierten Member ohne eigenen Kommentar, auch innerhalb von `implement SELF`. Der eigene Kommentar oder `$doc` eines Members hat Vorrang; Platzhalter und `SELF` werden je Ziel und Member expandiert.
- [x] **Editor:** `$doc` ist in Template-Vervollständigung, Hover und Highlighting enthalten.
- Belege: Umsetzung in `MixinFragmenter` (`DocAt`, `DocText`) und `MixinTemplateModelBuilder` (`DescriptionOf`, `ApplyDoc`, `InjectDoc`); Tests `MixinTests` (`Doc_IsAddedToGeneratedMember_WithPlaceholders`, `Doc_ExpandsMixinArguments_AndKeepsRawXml`, `MixinDescription_GeneratesDocsForMembers`, `OwnDoc_OverridesMixinDescription`, `MixinDescription_GeneratesDocsForImplementationMembers`) sowie `LSP.Tests.MixinTemplateTests`; Proposal `1.0/mixin-templates.md`.

## Mixin-Codevorschau mit Generated-Code-Lens

- [x] **Vorschau:** Der LSP rendert für ein Ziel aus den `GeneratedSources` der Expansion den generierten Code, gruppiert nach `// from mixin <Name>` mit Kopfzeile `// Generated code for <target>`. Die Expansion läuft auf dem aktuellen Editor-Buffer (inklusive ungespeicherter Änderungen), sonst auf der Datei. Qualifizierte `implement`-Ziele werden über das letzte Namenssegment gefunden; ohne Generat erscheint `// No mixin generated code for this target.`
- [x] **Lens:** Über Klassen, Structs, Interfaces, Enums, Unions und `implement … includes …`-Blöcken mit `includes` zeigt der LSP den CodeLens **Show generated code** (`socordia.showGeneratedCode`); er öffnet eine schreibgeschützte virtuelle Vorschau (`socordia-generated:`) neben dem Editor. Die Einstellung `socordia.generatedCodeLens.enabled` (Standard `true`) schaltet den Lens ab.
- [x] **Client und Protokoll:** Die VS-Code-Extension registriert Command und `TextDocumentContentProvider` für `socordia-generated:` und fragt `socordia/generatedSource` ab; `GeneratedSourceRenderer.UriOf` kodiert Ziel und Quelldokument in `socordia-generated:/<target>.scs?doc=<document>`.
- Belege: Umsetzung in `GeneratedSourceRenderer`, `GeneratedSourceHandler`, `CodeLensHandler`, `VSCode-Extension/Source/client/src/extension.ts` und `package.json`; Tests `LSP.Tests.GeneratedSourceTests` (URI-Roundtrip, Render, qualifiziertes Ziel, kein Generator, falsches Schema) und `LSP.Tests.CodeLensTests` (`GeneratedCodeLens_OpensThePreviewForATypeWithMixin`, `GeneratedCodeLens_IsOffWhenTheSettingIsOff`); Proposal `1.0/mixin-generated-code-preview.md`.

## SOC042 – Unbenutzte Mixin-Regel

- [x] **Analyse:** `UnusedMixinRuleAnalyzer` liest die Regeln und `$code`-Seiten einer Mixin-Quelle. Eine Regel, deren Seite in keiner `$code(side, …)`-Anfrage derselben Mixins vorkommt, wird gemeldet; `$code` in Regelrümpfen zählt, Vorkommen in Kommentaren und Strings nicht.
- [x] **Diagnose:** `SOC042` mit Titel `Unused mixin rule`, Schweregrad Warning und Kategorie Usage; die Meldung lautet `Rule for side '<side>' is never used: no $code in mixin '<mixin>' asks for '<side>'.` und umfasst den gesamten `$rule(…) { … }`-Block.
- Belege: Umsetzung in `UnusedMixinRuleAnalyzer`; Tests `UnusedMixinRuleTests`; Dokumentation in `learn/src/mixins.md` und `learn/src/diagnostics.md`; Proposal `1.0/mixin-templates.md`.

## Generierte Factories (Phase 40)

- [x] **`$factory`:** Ein Mixin kann mit `$factory Name(Parameter) { … }` eine statische Factory-Methode erzeugen. Der Kopf vor dem Block wird wie der Rumpf mit Platzhaltern, Loops und Transforms gerendert und enthält den Namen und optional die Parameterliste; ohne Klammern wird eine leere Parameterliste ergänzt. Fehlt der Name, meldet die Expansion `A generated factory needs a name.`. Die erzeugte Methode lautet `static func <Name>(…) -> <SELF>`.
- Belege: Umsetzung in `MixinLogic` (`RenderFactory`), `MixinFragmenter` (`RawLogicAt`), `PlaceholderParserHelpers` und `PlaceholderStatementParser`; Tests `MixinTests` (`Logic_Factory_GeneratesStaticMethod`, `Logic_Factory_RendersPlaceholdersInHeaderAndBody`, `GeneratedFactories_BuildTargetInstance`); Fixture `Fixtures/Features/generated-factories.scs`; Dokumentation in `learn/src/mixins.md`.

## Field-Defaults und Primary-Constructor-Synthese (Phase 40)

- [x] **Feld-Defaults:** `$init` weist Instanzfelder mit Initialisierer am Anfang des von ihm erzeugten Konstruktors zu, vor den expliziten Anweisungen des Rumpfs. `MixinLogicState` führt die Default-Quelltexte an den Feld-Metadaten mit; `MixinExpander` liest sie aus den Deklarationen und aus den Feldern geplanter Mixins.
- [x] **Primary-Constructor-Synthese:** Ohne expliziten Parameterkopf übernimmt `$init` die Primärkonstruktor-Parameter des Ziels samt `mut`. `PrimaryConstructorStage` erkennt den passenden generierten Konstruktor (auch aus generierten `implement`-Blöcken), fügt die Backing-Field-Zuweisungen dort ein und erzeugt weiterhin die Properties, aber keinen doppelten Konstruktor. Ein expliziter `$init`-Header bleibt unverändert.
- Belege: Umsetzung in `MixinLogic` (`MixinLogicMember`, `MixinLogicState`, `RenderInit`), `MixinExpander` (`MixinField`, `FieldsOf`, `PlannedFields`, `MixinSource`) und `PrimaryConstructorStage`; Tests `MixinTests` (`Logic_Init_AppliesFieldDefaults`, `Logic_Init_SynthesizesPrimaryParameters`, `Logic_Init_ExplicitHeaderIsKept`), `PrimaryConstructorTests` (`MixinInit_ReplacesTheGeneratedPrimaryConstructor`); Fixture `Fixtures/Features/init-defaults.scs`; Dokumentation in `learn/src/mixins.md`; Proposal `1.0/mixin-templates.md`.

## Statische Member-Loops (aus [ROADMAP.md](./ROADMAP.md))

- [x] **Statische Member:** `MixinLogic` erfasst `static` an Feldern, Properties, Methoden und Indexern des Ziels und setzt `IsStatic` des Ziels für `static class`; `MixinLogicState.FromTarget` übernimmt die Staticness der geplanten Felder und Properties, `MixinExpander` reicht sie durch. Die Kopie eines unveränderlichen Feldes in `$constants` erbt seine tatsächliche Staticness statt fest `true`.
- [x] **Auswertung:** `$isStatic()` prüft die Staticness des Zieltyps, `$isStatic(kind, Name)` die eines Members, und `$isStatic` steht als Loop-Wert bzw. `where:`-Filter in allen Member-Loops bereit. `MixinFragmenter` erkennt `$isStatic` wie `$isMutable` als Raw-Logic-Ausdruck. `MixinLogic.Render` unterscheidet `$const` jetzt per Identifier-Grenze von `$constants`, sodass `$constants(where: …)` nicht mehr als Variable gelesen wird.
- Belege: Umsetzung in `MixinLogic`, `MixinExpander` und `MixinFragmenter`; Tests `MixinTests` (`Logic_IsStatic_MatchesTargetStaticness`, `Logic_IsStatic_MatchesMembers`, `Logic_IsStatic_RendersAsExpression`, `Logic_IsStatic_AsLoopVariableInBody`); Dokumentation in `learn/src/mixins.md`.

## Attribute mit Parametern (Phase 40)

- [x] **Rendern:** Attribute von Mixins werden vor dem Anhängen an das Ziel als Vorlage gerendert. Argumente dürfen Mixin-Parameter und Platzhalter enthalten; `@Category($label, 3)` wird mit `includes Marked("core")` zu `@Category("core", 3)`. Führende Attribute und Attribute am Bodyanfang werden jeweils genau einmal an das Ziel angehängt.
- [x] **Bibliothekstemplate:** `MixinTemplateModelBuilder` und `MixinSourceText.AttributeText` erhalten den rohen Attributquelltext mit Platzhaltern; das Template einer Bibliothek speichert ihn unverändert und wendet ihn beim Konsumenten genauso an wie ein lokales Mixin.
- [x] **Logik:** `$attributes` liefert im Attribut-Loop `$attributeText` und die kanonischen Argumentwerte als `$arguments`; `$hasAttribute(Name, Argumente…)` verlangt exakt die angegebenen Argumentwerte in Reihenfolge, während `$hasAttribute(Name)` weiterhin nur den Namen prüft.
- Belege: Umsetzung in `MixinSourceText` (`AttributeText`, `AttributeArguments`, `DeclarationSource`), `AttributeParser`, `MixinTemplateModelBuilder`, `MixinExpander` und `MixinLogic`; Tests `MixinTests` (`AttributeArguments_PlaceholdersAreRendered`, `AttributesWithArguments_AppearOnceWithTheirArguments`, `AttributeArguments_SurviveTheLibraryTemplate`, `Logic_Attributes_ExposeArgumentsAndSupportMatching`); Dokumentation in `learn/src/mixins.md` und `Proposals/1.0/mixin-templates.md`.

## Quote und Splice (Phase 40)

- [x] **`$quote`/`$splice`:** Ein Mixin-Rumpf kann einen Baustein mit `$let name = $quote { … };` (oder `$const`) einmal festlegen und mit `$splice($name)` an beliebiger Stelle einsetzen, auch mehrfach und innerhalb von `$fields`-Loops. Platzhalter des Splice-Orts (`$name`, `$field`) werden in diesem Kontext aufgelöst. Ein unbekannter Name meldet `Mixin '…' has no quoted fragment named '…' to splice.`, und zu tiefe Rekursion wird gemeldet.
- Belege: Umsetzung in `MixinFragmenter` (`QuoteBindingAt`, `SpliceAt`), `MixinExpander` (`RenderBody`, `ApplyContextVariables`), `MixinTemplateModelBuilder` (Graph-Pfad für Quote/Splice abgeschaltet), `MixinTemplateRenderer`, `MixinTemplateBuilder`/`MixinTemplate` (Runtime), `MixinTemplateWriter`/`MixinTemplateReader`; Tests `MixinTests` (`Quote_Splice_*`); Dokumentation in `learn/src/mixins.md`. Noch offen: Graph-Fallback-, Runtime-Roundtrip- und `$const`-Tests sowie Proposal `1.0/mixin-templates.md`.

## Standardmixin `CopyFrom` (Phase 40)

- [x] **`CopyFrom(other)`:** `Socordia.Base/Mixins/CopyFrom.scs` setzt jedes Feld des Empfängers auf das Feld von `other`; der Empfänger bleibt dieselbe Instanz, `other` bleibt unverändert. Die Feldzuweisung ist als `$quote` definiert und wird im `$fields`-Loop von `CopyFrom` gesplicet. Felder müssen `mut` sein.
- Belege: Mixin `Socordia.Base/Mixins/CopyFrom.scs`; Fixture `Fixtures/Mixins/copy-from.scs`; Tests `CopyFromMixinTests` (`CopyFrom_SetsTheFieldsOfTheReceiver`, `CopyFrom_LeavesTheOtherValueUnchanged`); Dokumentation in `learn/src/mixins.md`.

## Enum-Mixin `EnumMembers` für alle Enums (Issue #255)

- [x] **`Name`, `Value`, `Parse`:** `Socordia.Base/Mixins/EnumMembers.scs` gibt jedem Enum die Properties `Name` (Mitgliedsname) und `Value` (Zahlenwert) sowie die statische Methode `Parse(text)`, die bei einem unbekannten Namen wirft.
- [x] **Alle Enums:** `Socordia.Base/Extensions/Enums.scs` enthält `implement System.Enum includes EnumMembers;`. `MixinExpander.Expand` schreibt diesen Block in je einen `implement`-Block pro deklariertem Enum des Kompilats um, weil `System.Enum` als Referenztyp sonst nicht zum Enum-Ziel passt.
- Belege: Umsetzung in `MixinExpander` (`Expand`); Fixtures `Fixtures/Features/extension-enum-all.scs` und `Fixtures/Mixins/enum-members-base.scs`; Tests `ExtensionMethodTests` (`Enum_ImplementingSystemEnumReachesEveryEnum`, `Enum_BaseMembersNameValueAndParse`, `Enum_ParseThrowsForUnknownName`).
- Grenzen: Enums aus Referenzassemblies (z. B. `System.DayOfWeek`) bekommen die Member nur über ein eigenes `implement`. Die Umschreibung wirkt nur auf Enums der aktuellen Kompilierung. `Value` liefert den Zahlenwert über `Convert::ToInt32(self as obj)`, weil ein direkter Cast eines Enums auf `i32` nicht erlaubt ist.

## String-Enums (Issue #256)

- [x] **`enum X : string`:** Ein Enum mit `string` als Basistyp wird vor der Typensammlung in eine Klasse umgeschrieben. Jeder Member ist eine statische Instanz, die seinen Text in `Value` trägt. `==` und `!=` vergleichen den Text.
- [x] **Fehler:** Member ohne Text, doppelter Text und Mixins am String-Enum werden gemeldet.
- [x] **Index:** Jeder Fall bekommt `Index`, seine Position in der Deklaration. `==` und `match` vergleichen den Index; `Value` bleibt der Text.
- [x] **`Parse(text)`:** Liefert den Fall mit diesem Text und wirft bei unbekanntem Text.
- [x] **Impliziter Cast `i32` → String-Enum:** `let c: Color = 1;` liefert den Fall an Position 1. Eine Zahl ohne Fall wirft wie `Parse`.
- [x] **`match` und Vollständigkeit:** Ein `match` über ein String-Enum prüft die Fälle wie ein CLR-Enum. Ein fehlender Fall ist ein Fehler, ein Catch-all ist nicht nötig, wenn jeder Fall einen Arm hat. Die Erkennung läuft über `StringEnumAttribute`, das der Compiler an die generierte Klasse hängt (`ClassDeclaration.IsStringEnum`).
- Belege: `StringEnumRewriter` und `StringEnumStage` (eingehängt in `Driver` nach `MixinExpansionStage`); `CollectClassesListener` (setzt `StringEnumAttribute`); `MatchLowering` (`IsEnumLike`); Runtime-Attribut `StringEnumAttribute`; Fixtures `Fixtures/Features/string-enum.scs`, `Fixtures/Features/string-enum-match.scs`, Fehler-Fixtures `Fixtures/Errors/string-enum-*.scs`; Tests `ExtensionMethodTests` (`StringEnum_*`); Proposal `Proposals/1.0/string-enums.md`.
- Grenzen: Der `==`-Operator steht im Generator, nicht im `Equality`-Mixin, weil der Mixin bei statischen Feldern mit `field.IsInstance` scheitert. Der Index ist nur zur Laufzeit relevant und wird nicht in den Metadaten gespeichert. Ein Enum ohne Wert ist nicht als Standard definiert.

## Verschachtelte Typen und `$type` (aus Issue-Entwurf `nested-types.md`)

- [x] **Verschachtelte Typen:** Eine `class`, `struct` oder `enum` im Körper einer Klasse oder Struktur wird als CLR-verschachtelter Typ angelegt (`Outer+Inner`) und über `Outer.Inner` angesprochen. `interface` wird im Körper geparst, aber noch nicht gebunden.
- [x] **Mixin-generierte verschachtelte Klassen:** Eine Klasse im `implement SELF`-Block eines Mixins landet als verschachtelter Typ am Ziel.
- [x] **`$type`-Platzhalter:** `$type SELFBox { … }` in einem Mixin erzeugt pro Zieltyp eine verschachtelte Klasse, deren Name `SELF` durch den Zieltyp ersetzt (`PersonBox`). In ihrem Körper bezieht sich der Name des Platzhalters auf die verschachtelte Klasse selbst.
- [x] **Namensauflösung:** Ein Typname, der im umgebenden Typ verschachtelt ist, hat Vorrang vor einem gleichnamigen Modultyp. Mixin-Typen werden bei der Namensauflösung übersprungen (`TypeLookup`), deshalb darf ein verschachtelter Typ denselben Namen wie ein Mixin tragen.
- Belege: `TypeMemberParser` (Schlüsselwörter im Körper), `CollectClassesListener`, `CollectStructsListener`, `CollectEnumListener` (`CreateNestedType`), `CollectClassMembersListener` (Kinder), `TypeNameBinder` und `TypeLookup`, `MixinExpander` (verschachtelte Klassen aus `implement SELF`), `MixinLogic` (`RenderType`), `MixinFragmenter` und `PlaceholderParserHelpers` (`type`); Tests `ExtensionMethodTests` (`NestedClass_*`, `NestedStructAndEnum_*`, `TypePlaceholder_*`), `BuilderMixinTests`; Fixtures `Features/nested-class.scs`, `Features/nested-struct-enum.scs`, `Mixins/type-placeholder.scs`, `Mixins/builder.scs`.
- Grenzen: Der Enum-Zugriff `Outer.Mode::Slow` ist nicht geprüft. Verschachtelte Interfaces sind nicht gebunden. Der Builder setzt voraus, dass der Konstruktor des Zieltyps alle Felder in Deklarationsreihenfolge nimmt. Der Proposal-Entwurf `Proposals/planned/nested-types.md` ist noch nicht auf den Stand gebracht.

## Collection-Initializer mit `[...]` (Issue #258)

- [x] **Zieltyp:** `[...]` erzeugt jede konkrete Collection mit parameterlosem Konstruktor und passenden `Add`-Methoden, wenn der Zieltyp aus Variablendeklaration, Zuweisung, Rückgabe oder Argument bekannt ist. `List<T>` wird über `Add(T)` befüllt, `Dictionary<K,V>` über `Add(K,V)` mit Tupel-Einträgen `(key, value)`. `List<(K,V)>` behandelt das Tupel weiterhin als Elementwert.
- [x] **Add-Überladungen:** Hat ein Typ mehrere `Add`-Methoden, wird pro Eintrag die passende Überladung gewählt (exakter Treffer vor Konvertierung). Einzelwert- und Paar-`Add` lassen sich in einem Literal mischen.
- [x] **Array-Fallback:** Ohne passenden Collection-Zieltyp – etwa bei `T[]`, Sequenz-Interfaces oder ohne Zieltyp – entsteht wie bisher ein Array. Spreads werden auch in Collections mit `Add(T)` unterstützt.
- [x] **Diagnosen:** Falsche Eintragsformen, inkompatible Element-/Schlüssel-/Werttypen und Spreads in Collections mit `Add(K,V)` werden am Eintrag gemeldet.
- Belege: Fixture `Fixtures/Features/collection-initializer.scs`; Tests `CollectionInitializerTests` (17 Tests).

## Default-Type-Arguments

- [x] **Typparameter mit Standard:** Ein Typparameter kann einen Standard tragen, geschrieben `V = string`. Das geht bei `class`, `struct`, `interface`, Funktionen, Methoden und Mixins. Ein Standard darf einen früheren Typparameter nennen (`Pair<T, U = T>`) und erhält dann dessen aufgelöstes Argument; sonst wird der Name im Namespace des deklarierenden Typs und in den sichtbaren Namespaces aufgelöst.
- [x] **Verkürzte Typen und Aufrufe:** `Cache<i32>` ist derselbe CLR-Typ wie `Cache<i32, string>`. Bei Aufrufen wird eine vollständige Typargumentliste wie geschrieben verwendet; eine kürzere Liste startet die Inferenz, und nur Parameter, die die Inferenz nicht bindet, nehmen ihren Standard. Nur nachgestellte Parameter können fehlen, und jeder muss einen Standard haben; sonst wird `'<Name>' has no default` gemeldet. Mehrdeutige Treffer über Standards melden `Generic type '…' matches more than one definition; write all type arguments`, ein `Cache::new()` ohne Typargumente meldet `cannot be inferred here; write them explicitly`. Constraints werden auf der vollständigen Argumentliste geprüft.
- [x] **Metadaten und Mixins:** Standards stehen als `TypeParameterDefaultAttribute(parameter, type)` an Klassen, Strukturen, Schnittstellen und Methoden; Mixin-Standards liegen im vorhandenen Mixin-Template. Bei Mixins wird ein fehlender Standard an der `includes`-Zeile gemeldet. Es entstehen keine zusätzlichen CLR-Aritäten oder Wrappertypen; C#-Aufrufer geben weiterhin alle Typparameter an.
- Belege: Umsetzung in `TypeParameterDefaultAttribute` (`Socordia.Runtime/CompilerService`), `TypeParameterDefaults` und `TypeNameBinder` (`Socordia.Semantics/Binding`), `Utils` (`MethodTypeParameterDefault`, Mixin-Auflösung, `EmitTypeParameterDefaults`), `CallExpressionListener`, `MixinExpander` sowie `MixinTemplateWriter`/`MixinTemplateReader`; Parser in `ClassDeclarationParser` (`ParseTypeParameters`), `SignatureParser` und `MixinDeclarationParser`; Tests `TypeParameterDefaultTests` (13) und `MixinTypeParameterDefaultTests` (2); Proposal `Proposals/1.0/default-type-arguments.md`; Dokumentation in `learn/src/the-basics/data-1/generics.md`.
- [x] **Postfix `?` als unpacking-Operator:** `option?` und `result?` liefern den Wert und werfen bei leer bzw. Fehler eine `InvalidOperationException`, wie `Unwrap`. `Option<T>` und `Result<T, E>` in `Socordia.Base` haben `static operator func unpacking`. Teil von `postfix-unpack-and-null-conditional`; `!.` (Null-Conditional) ist noch offen.
  - Umsetzung: Die Zuordnung hieß `suf?`, der Lookup sucht aber mit dem Operatortext `?`, deshalb wurde sie nie gefunden. Jetzt ist der Schlüssel `?` (`OperatorOverloadingHelpers`).
  - Belege: Fixture `unpacking` und `UnpackingTests`.
- Grenzen: Ein Standard auf einem nicht nachgestellten Parameter wird angenommen, kann aber nie weggelassen werden, weil ein Parameter ohne Standard folgt. Die Standards sind Text in den Metadaten, daher werden nur einfache Namen und frühere Typparameter aufgelöst, keine zusammengesetzten Typen. Enums bleiben nicht-generisch, generische Unions nehmen keine Standards.

## Rekursive Mixin-Vorlagen und `Mapper`

- [x] **Parametrisierte Quotes:** `$let name = $quote(a: string) { … };` mit `$splice(name, …)`, Rekursion, `$for`, `$set`, `$if`/`$else`, Typ- und Attributabfragen und `$error(…, at:)`. Proposal `experimental/mixin-recursive-templates.md`; Tests `MixinScriptTests`.
- [x] **`Mapper<TSource, TTarget>`:** vollständig in `Socordia.Base/Mixins/Mapper.scs`, ohne Mapper-Code im Compiler; dazu die Attribute `@IgnoreSource` und `@Uses`. Tests `MapperMixinTests`.
