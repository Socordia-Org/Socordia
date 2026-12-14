  - Stand nach unit_group-Arbeit: Einheiten in Socordia.Base (SI) sind mit Gruppen verknüpft; Gruppen als Typ und Umrechnung auf die Basiseinheit laufen (Test `UnitGroup_ConvertsToBaseUnit`). Das Issue selbst bleibt offen, bis `Measurement::Parse` und der Module-Initializer umgesetzt sind.
# Socordia – Roadmap

Stand: 2026-12-14 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (18 offen) und den Projektdateien der geklonten Repos.

Die übrigen Repos der Organisation (VSCode-Extension, learn, learn-solution, socordia-templates, socordia-org.github.io, Proposals) haben **keine offenen Issues**. Sie werden in den Phasen 2 und 3 nur für Upgrades berücksichtigt.

---

## Phase 2 – Dependency-Update und Upgrade auf .NET 11

Ziel: alle Projekte auf **net11.0** und alle NuGet-Pakete auf den aktuellen stabilen Stand. Cilica braucht .NET 10+, deshalb ist dieser Schritt Voraussetzung für Phase 3.

### 2.1 Hartkodierte Zielframeworks (teilweise)

`learn-solution/Solution/Solution.scsproj` steht inzwischen auf net11.0. Offen ist noch:

| Datei | Aktuell | Ziel |
|---|---|---|
| `socordia-templates/socordia-templates.csproj` | net9.0 | net11.0 |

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

- [x] #223 Add params parameter
  - Syntax: `func hello(x: i32, ...values: f32) {}` — der Name ist Pflicht, weil der Rumpf das Array lesen können
    muss; die Form `...f32` aus dem alten Plan wird ebenfalls gelesen und lässt den Parameter unbenannt. Ein Aufruf
    `hello(1, 2.0f, 3.0f)` sammelt die überzähligen Argumente in einem `f32[]`.
  - Der Parameter wird als `T[]` deklariert und trägt `System.ParamArrayAttribute` — die Laufzeitkonvention, damit
    ein Aufruf den Parameter erkennt. Die geplante eigene Liste `ParamsFunctions` entfällt damit. Aufrufe aus einer
    anderen Kompilation finden den Parameter noch nicht: dort meldet ein importiertes `MethodDesc` seine `ParamDef`s
    nicht.
  - Details und die offene Grenze (Array-Literale) stehen in
    [implemented.md](./implemented.md#params-parameter-223-aus-roadmapmd).
- [x] #222 Add out parameter to functions
  - `out`-Parameter gehen jetzt auch an einem Mitglied und an einer Schnittstelle als Zeiger (`T&`) mit
    `ParameterAttributes.Out`; vorher tat das nur eine freie Funktion.
  - Ein Aufrufer kann sie füllen: die Kandidatensuche vergleicht den Wert mit dem Typ hinter dem Zeiger, und
    `Utils.ConvertArguments` gibt dem Aufruf die Adresse der Variablen statt ihres Werts
    (`ConvertParameter`). Vorher war ein `out`-Aufruf aus Socordia-Quelltext unmöglich
    („No matching overload").
  - Offen: Ein Ausdruck, der keine Variable ist, kann nicht als `out`-Argument dienen; das meldet die IR-Prüfung.
- [x] #207 Make primary ctor working
  - Syntax wie in C#: `class Person(name: string, age: i32)`, auch an einem `struct`. Erzeugt werden die Property je
    Parameter (privat befüllt, `mut` macht sie schreibbar) und der passende `.ctor`; Details und Grenzen stehen in
    [implemented.md](./implemented.md#primary-constructor-207-aus-roadmapmd).
- [x] #208 generate a copy ctor like C# records does
  - `Copy` in `Socordia.Base.Mixins` erzeugt das Paar eines C#-Records: `constructor(original: SELF)` liest die Felder
    des Originals, `Copy() -> SELF` ruft `SELF::new(self)`. Ein handgeschriebener Constructor des Typs bleibt damit
    unberührt, und der Feld-Constructor `Type::new(…)` verschwindet nicht: nur ein *geschriebener* Constructor
    verdrängt ihn (`CopyMixinTests`).
  - Offen: nur `for class`. Ein Struct mit zwei Constructoren löst `Type::new(…)` noch nicht auf.
- [x] #210 generate Deconstruct for classes/structs
  - Als Mixin `Deconstruct` in `Socordia.Base.Mixins`: `includes Deconstruct` erzeugt `func Deconstruct(out __X: i32, …)`
    mit einem `out`-Parameter je Feld, gefüllt aus den Feldern der Instanz. Die Namen tragen `__`, weil ein Parameter
    das gleichnamige Feld verdeckt und es kein `this.` gibt.
  - Umgesetzt ist inzwischen auch die Zerlegungssyntax `let (x, y) = p;`: sie ruft `Deconstruct` des Typs auf, ein
    Name je out-Parameter, in Deklarationsreihenfolge (`DeconstructionTests`). Zu viele Namen, ein unveränderlicher
    Name oder ein Typ ohne den Mixin werden gemeldet.
  - Offen: keine automatische Erzeugung ohne `includes`.
- [ ] #182 Define multiple variables with one single line (Feature)
  - `let (x, y) = p;` arbeitet über `Deconstruct` (siehe #210). Was fehlt, sind die beiden anderen Formen des Issues:
    `let (x, y) = (1, 2);` (Tupel-Ausdruck, siehe „Bekannte Fehler“) und `let (x, y) = 42;` (beide Namen mit demselben
    Wert) — beide melden noch einen Fehler.
- [ ] #183 Is Pattern for ranges (Feature)
- [ ] #218 working unit of measure types
  - Geprüft (Stand dieses Commits): Ein Literal `11<kg>` bricht in der IR-Prüfung ab (`Argument 0 must match the parameter type`). `Measurement::Parse` und ein Module-Initializer existieren nicht. Offen.
  - Ursachenanalyse: Der Typ der Einheit (CollectUnitsListener) und der .ctor(this, value) sind konsistent (beide valueType aus node.Type). CreateUnitLiteral ruft unit.FindMethod(".ctor") ohne Überladungsprüfung auf und konvertiert den Wert mit ConvertInst nach valueField.Type. Der fehlschlagende Aufruf ist noch nicht im IR isoliert; das ist der nächste Schritt.
  - Noch offen: Parse-Symbol pro Einheit, Registrierung im Module-Initializer, Measurement::Parse.
- [ ] #220 implement decimal type use (Feature)
- [ ] #219 add module initializer (Feature)
- [ ] #217 add metrices

### 4.2 Umgesetzte Sprachkonstrukte (prüfen und ggf. schließen)

Umgesetzte Punkte stehen in [implemented.md](./implemented.md#phase-4--umgesetzte-sprachkonstrukte-aus-roadmapmd).

- [x] #195 for loop is implemented
  - `for x in a..b` und `for x in a..b { … }` laufen über eine Range; `break`, `continue`, Sprungmarken, verschachtelte
    Schleifen, typisierte Laufvariable und ein Rumpf ohne Klammern sind abgedeckt (`ForLoopTests`, 14 Fälle).
- [x] #196 extension methods are implemented
  - Eine Erweiterung ist ein `implement`-Block: die Mitglieder darin werden zu Methoden des Ziels, und ein Aufruf über
    eine Instanz erreicht sie (`InstanceMethodTests`). Das gilt auch für einen Typ, den das Programm nicht selbst
    erklärt — `implement System.String { func Shout() -> string { … } }` übersetzt (geprüft mit dem Compiler).
- [x] #197 unit of measure types are implemented
  - Eine Unit wird als eigener Typ mit einem Rohwertfeld `value__` ausgegeben (`FeatureTests.UnitOffset_WithNumber_KeepsUnit`
    liest den Wert über dieses Feld), und die Regeln rechnen zwischen Units um (`MixedUnitAddition_ConvertsWithRule`,
    `TransitiveConversion_ChainsRulesThroughMiddleUnit`).
- [ ] #198 classes, structs, unions are implemented
  - Klassen und Structs laufen (Felder, Constructoren, Methoden, Wertkopie: `StructValueTypeTests`, `FieldAccessTests`).
  - Offen: `union` scheitert im Parser. `union Content(string, object);` meldet einen Spaltenindex-Fehler, und auch
    `union Number { Whole: i32; }` bricht mit „Unexpected Expression :" ab. `FeatureFixtureTests` führt das Fixture
    deshalb unter „known broken".
- [x] #199 free functions are implemented
- [x] #200 global variables are implemented
  - Eine globale Variable steht wie eine freie Funktion im `Globals`-Typ; ein Initialisierer landet in einem
    generierten statischen Constructor (`FeatureTests.GlobalVariable_AppliesInitializer`,
    `GeneratedStaticConstructor_IsCompilerGenerated`).
- [ ] #201 discriminated union is implemented
  - [x] Form: `type Shape = | Circle(radius: i32)` wird als `sealed` Struct mit `UnionAttribute` und einem
    verschachtelten Struct pro Fall ausgegeben (`DiscriminatedUnionTests`).
  - [ ] Gleichheit (`Equals`/`GetHashCode`) für Socordia-DUs implementieren
  - [ ] Mustervergleich (`switch`) über Socordia-DUs
  - [ ] Abgleich mit C#-Union-Metadaten (Attribute, Signaturen) als Testgruppe
  - Hinweis: Die C#-`case`-Syntax ist im .NET-11-SDK noch nicht verfügbar. Socordia behält seine eigene Syntax (`type X = | Name(feld: typ)`).
- [ ] #203 Ranges are implemented
  - `for x in a..b` läuft über eine Range, beide Grenzen inklusive, Richtung nach der Reihenfolge der Grenzen
    (`ForLoopTests`, 14 Fälle bis hin zu Sprungmarken und typisierten Laufvariablen).
  - Offen: eine exklusive Form (`0..<3` wird als Ausdruck gelesen und abgelehnt) und `Enumerable.Range` als Grundlage —
    das Issue verlangt beides.
- [x] #204 member functions are implemented
  - Ein Mitglied steht in einem `implement`-Block; Aufruf, Feldzugriff und Zuweisung funktionieren
    (`InstanceMethodTests`, `FieldAccessTests`, `OverrideTests`).
  - Offen: Ein `func` **im Klassenrumpf** wird geparst, aber nicht an den Typ gehängt (`No matching member 'Get' on
    'Pipe'`), und ein `prop` im Klassenrumpf bricht mit „No value for property with key Modifiers" ab.
- [x] #205 interfaces are implemented
  - Eine Schnittstelle wird als abstrakte virtuelle Signatur ausgegeben, ein Typ wird auf ihr Mitglied gemappt, und ein
    Aufruf über die Schnittstelle erreicht die Methode des Typs (`InterfaceTests`, sieben Fälle bis hin zu `as` und
    einer Schnittstelle der Laufzeit).
- [x] #206 Ctor and dtor are implemented
  - `constructor`, `destructor` und `finalizer` werden geparst und als `.ctor`, `dtor` und `Finalize`-Override emittiert (Tests `Constructor_IsEmittedAsCtor`, `Destructor_IsAnOrdinaryCallableMethod`, `Finalizer_OverridesFinalize`).
  - `Type::new(...)` erzeugt eine Instanz über den passenden `.ctor`, und `Type::Member(...)` ruft ein statisches Member auf (Tests `New_CreatesAnInstance`, `StaticMember_IsCalledOnTheType`).
  - Felder zuweisen geht inzwischen: `implement Point { constructor(x: i32) { X = x; } }` schreibt das Feld des
    Empfängers (`instance-methods.scs`, `FieldAccessTests`). Die frühere Notiz hier war veraltet.

### 4.3 Infrastruktur und Tooling

- [x] #202 vs code extension is ported to new ast (betrifft VSCode-Extension)
  - Der Sprachserver arbeitet auf `Socordia.CodeAnalysis.AST` (Projektverweis), Loyc- oder Backlang-Reste gibt es
    nicht mehr; Dokumentfilter und Dateiendungen sind `.scs` und `.scsproj`, der registrierte Debugger heißt
    `socordia`. Der Debug-Adapter hängt an keiner AST.
  - Beim Abhaken gefunden und behoben: Die Vorlage für `tasks.json`/`launch.json` suchte `*.scproj` und fand damit
    nie eine Projektdatei - es wurde also nichts erzeugt -, und sie nannte als Debugger-Typ `dotnetdbg` statt
    `socordia`.
- [x] #209 operator overloading is implemented
  - `operator func add(lhs: T, rhs: T)` in einem `implement`-Block wird als statische `op_Addition` mit `SpecialName`
    emittiert (`OperatorOverloadingTests`). Wie in C# stehen **beide** Operanden in der Deklaration; ein unbekannter
    Name bleibt eine gewöhnliche statische Methode.
  - Aus dem Quelltext aufrufbar: `a + b` ruft `op_Addition` auf, `==`/`!=` je ihre eigene Deklaration
    (`Addition_CallsTheOperatorOfTheDeclaringType`, `Equality_CallsTheOperatorOfTheDeclaringType`).
  - Eine Deklaration mit falscher Stelligkeit ist kein Operator für den Ausdruck: statt eines Absturzes
    („Index was outside the bounds of the array") meldet der Compiler `No operator '+' for 'Box' and 'Box'`
    (`OperatorWithTheWrongNumberOfOperands_IsReported`). Zwei Referenztypen vergleichen weiterhin über `==`/`!=`.
- [x] #214 All nodes have their source location saved
  - Jeder Knoten trägt seine Stelle im Text: `ParsePrimary` und `TypeNameParser` nehmen die Token vom ersten bis zum
    letzten gelesenen, ein Identifier sein eigenes Token, eine Signatur ihren Namen bis zur schließenden Klammer, ein
    Block seine geschweiften Klammern; zusammengesetzte Knoten ohne eigenen Text erben die Stelle ihres Konstrukts.
  - Nachweis: `SourceLocationTests` prüft Deklarationen, Anweisungen, Parameter und Ausdrücke (Aufruf, Memberzugriff,
    Cast, Array, Zerlegung) — je Knoten ein Span, keine Parsefehler (`EveryNodeKnowsWhereItStands`,
    `EveryNodeOfAnExpressionKnowsWhereItStands`).
  - Ausgenommen bleiben die Platzhalter `EmptyNode` und `NoTypeName`, die für nichts im Text stehen.
- [ ] #215 Compiler debugging options

## Hinweise

- Die 19 geschlossenen Issues sind nicht aufgeführt. Die Liste oben enthält nur offene Punkte.
- Die Issue-Zusammenfassung stammt von den Titeln. Die Beschreibungen wurden nicht einzeln gelesen.

## Phase 5 – Compiler-Kompatibilitätstests (in Arbeit)

- [ ] **Offen:** src/SocordiaC und Socordia.Build.Tasks referenzieren LanguageSdk.Templates.Core über einen relativen Pfad außerhalb des Repos (..\..\..\LanguageSdk.Templates). Das ist nicht portabel. Der Fork muss als Paket veröffentlicht oder per Submodule eingebunden werden.
- [ ] Metadaten-Vergleich mit einer C#-Referenz (Typen, Methoden, Signaturen) als zweite Testgruppe.
- [ ] IL-Vergleich mit einem Disassembler (z. B. ICSharpCode.Decompiler) als dritte Testgruppe.
- [ ] Regressionstests für out-Parameter, globale Variablen, Klassen und SdkSample/program.scs (offen, siehe Priorität 1).
- [x] **Geprüft (2026-12-14):** Zwei Einträge der Liste „known broken" in `FeatureFixtureTests` waren nur veraltete
  Fixtures, keine Lücken: `class-members.scs` schrieb `x: i32;` ohne `let`, `unit.scs` schrieb `unit cm;` ohne
  `of f64;`. Beide sind korrigiert und die Einträge entfernt; die Fixtures übersetzen jetzt. Offen bleiben dort
  `union`, `delegate`, `initializer-list`, `sizeof` und `tuple` (jeweils mit dem Fehler des Compilers belegt).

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
6. Voraussetzung erfüllt: der frühere Fehler `unit cm` (NullReferenceException) tritt nicht mehr auf; ein Parameter vom Typ `unit cm` kompiliert (geprüft mit `unit cm of f64; func measure(x: unit cm) -> none { }`).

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
- Operatorüberladung allgemein. Vorhanden sind Unit-Arithmetik und die Operator-Deklaration (`operator func add(lhs, rhs)` in `implement` wird zu `op_Addition`), und ein Operator ist aus dem Quelltext aufrufbar (siehe #209).
- Attribute mit Parametern und Laufzeit-Zugriff (Reflection).
- `catch` mit `when`-Filter.
- Benannte Tuple-Elemente (`(x: 1, y: 2)`).

Offen (noch nicht entschieden):
- Reihenfolge. Die Wiederherstellungen sollten vor den Neuerungen stehen, weil die Tests darauf aufbauen.

## Phase 13 – Mixins (geplant)

Die Schritte 1 bis 4 sind umgesetzt und in [implemented.md](./implemented.md#mixins--phase-13-schritte-1-bis-4-aus-roadmapmd) beschrieben; offen ist Schritt 5.

Ziel: Ein Typ bindet Mixins mit `includes` ein, und Nutzer deklarieren eigene Mixins mit `mixin`. Die Sprache selbst ist in `learn/mixins.md` dokumentiert (Syntax, Grammatik, Expansionsschritte, Diagnosen, Standardmixins); hier steht die Umsetzung.

Ausgangslage: `includes` ist seit langem dokumentiert, im Compiler aber unbekannt – `TokenType` kennt weder `mixin` noch `includes`. Einziges Überbleibsel ist `CommonIR.GenerateGetHashCode`, das nirgends aufgerufen wird.

Die Phase baut auf [Phase 11 – Macros](#phase-11--macros-geplant) auf: Mixin-Parameter nutzen dieselben Kinds (`expr`, `name`, `type`, `block`) wie Makro-Parameter, und Mixin-Quelltext reist wie Makro-Quelltext über `MacroLibAttribute` in referenzierten Bibliotheken.

- [x] **Schritt 5 – Standardmixins**
  - `Socordia.Base/Mixins` enthält `Equality.scs`, `EqualityBy.scs`, `Hashing.scs`, `Comparable.scs`, `Ordering.scs`, `Tolerance.scs`, `Arithmetic.scs`, `Aggregates.scs`, `Ranging.scs`, `Increment.scs`, `Identified.scs`, `Versioned.scs`, `Copy.scs`, `Disposable.scs`, `ToString.scs`, `Serialize.scs`, `Deserialize.scs`, `DebugPrint.scs` und `Packable.scs`. Alle sind über `$fields` feldunabhängig; `StandardMixinTests` kompiliert die Mixin-Quellen mit einem Fixture und ruft die erzeugten Mitglieder auf (Werte, Operatorverhalten, Feldkopie).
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
  - Nicht möglich, solange die Sprache sie nicht hergibt (siehe „Bekannte Fehler“, in `learn/mixins.md` tabelliert): die generischen BCL-Schnittstellen `IEquatable<T>` und `IComparable<T>` (Generics). `System.IComparable` ist möglich, weil `as` von `obj` jetzt entpackt. `ToString` ist nicht mehr blockiert, weil Text jetzt zur Verfügung steht.
  - `System.HashCode` ist als Bauplatz für `GetHashCode` vorgesehen, aber `HashCode::Add<T>` und `HashCode::Combine` sind generisch und damit nicht aufrufbar; `Hashing` mischt die Felder deshalb selbst (`17`, `* 31`, `+`).
  - `Hashing` deklariert `GetHashCode` als `override`, sodass die Methode `System.Object.GetHashCode` ersetzt und eine Hashtabelle sie aufruft (`StandardMixinTests.GetHashCode_OverridesTheRuntimeMember`). Der ungenutzte Bauplatz `CommonIR.GenerateGetHashCode` ist damit entfernt.
  - Transport für Bibliotheken: Der Mixin-Quelltext reist wie der Makro-Quelltext im `MacroLibAttribute` (`Driver.AddLibrarySource`), und `MixinExpansionStage` liest die Deklarationen referenzierter Bibliotheken über `ReferencedMacroSources`. `DefaultImportTests.BaseMixin_IsUsableThroughTheReference` prüft, dass ein Programm die Mixins der Basisbibliothek nutzt, ohne deren Quellen erneut zu übersetzen. Ein `import` ist dafür nicht nötig: `Socordia.Base.Mixins` steht wie `Socordia.Base`, `Socordia.Base.Units` und `Socordia.Base.Macros` in `DriverSettings.DefaultImports`, und die Auflösung eines Mixins läuft ohnehin über den einfachen Namen aus allen gesammelten Deklarationen. Ohne Referenz auf die Bibliothek meldet `includes Equality` weiterhin „Mixin 'Equality' is not known.“

Offen aus den abgeschlossenen Schritten:
- Offen aus Schritt 4: der Sprung **auf** einem generierten Mitglied, wenn das Mixin aus einer referenzierten Bibliothek kommt. Sein Quelltext reist als Zeichenkette im `MacroLibAttribute` der Assembly; es gibt also keine Datei, in die der Editor springen könnte. Hover zeigt für diesen Fall Signatur und `From mixin 'Name'`. Für ein Mixin, das im Projekt selbst liegt, springen Hover und Definition zur Deklaration, ebenso der Name in `includes`.

Offen (noch nicht entschieden):
- Ob ein `mixin` generisch werden soll; die Sprache hat derzeit keine Typparameter, also entfällt es vorerst.
- Ob `requires` auch Signaturen prüft (Mitglied vorhanden) oder zunächst nur Schnittstellen.
- Reihenfolge gegenüber [Phase 12](#phase-12--sprachfeatures-für-vollständige-net-nutzung-geplant): Mixins brauchen keine Member-Zugriffe zur Laufzeit, sind also unabhängig. Sinnvoll ist Schritt 1–3 direkt nach den Makros, Schritt 5 erst, wenn Klassen Ausgabe erzeugen (siehe „Bekannte Fehler“).

## Bekannte Fehler (Compiler)

Behobene Fehler stehen mit ihrer Begründung in [implemented.md](./implemented.md#compiler-fehler-behoben-aus-roadmapmd).

- [ ] **Member im Klassenrumpf:** Ein `func` oder `prop`, das direkt im Rumpf einer `class`/`struct` steht, hängt
  nicht am Typ. Das `func` wird geparst und dann wie eine freie Funktion gesammelt, sodass `p.Get()` „No matching
  member 'Get' on 'Pipe'" meldet und der Rumpf die Felder nicht sieht; ein `prop` bricht schon beim Sammeln mit
  „No value for property with key Modifiers" ab. Felder (`let X: i32;`) im Rumpf funktionieren, und ein Mitglied in
  einem `implement`-Block ist der Weg, der übersetzt (siehe #204).

- [ ] **Property ohne Metadaten-Eintrag:** Eine Property wird über ihre Accessoren (`get_X`, `set_X`) emittiert, aber nicht als Property-Zeile in den Metadaten: `Cilica.AsmIO.PropertyDef` hat nur einen internen Konstruktor, und `TypeDef` bietet keine Methode, eine Property anzulegen. Für Socordia-Code ist die Property vollständig nutzbar; ein C#- oder Reflection-Consumer sieht nur `get_X`/`set_X`. Behoben werden kann das erst mit einer öffentlichen API in Cilica.

- [ ] **Generische Typnamen:** `GenericTypeName` wird geparst, aber nirgends aufgelöst; `implements System.IEquatable<Point>` kompiliert und erzeugt trotzdem keine Schnittstelle. Deshalb sind die generischen BCL-Schnittstellen und `System.HashCode.Add<T>`/`Combine` nicht nutzbar.
- [ ] **Keine Zero-Extension unsignierter Ganzzahlen:** Der Emitter von Cilica kann `u8`, `u16` und `u32` nicht in einen breiteren Ganzzahltyp erweitern; der Versuch endet in „Operation is not valid due to the current state of the object“. `ImplicitTypeCastTable.CanEmitWidening` bietet diese Umwandlung deshalb gar nicht erst an: `let wide: i64 = small;` mit `small: u32` meldet „Type mismatch“, und `u8 + i16` meldet „they have no common type“. In die Fließkommatypen (`f32`, `f64`) funktioniert die Erweiterung. Behebbar erst mit einer Korrektur in Cilica.
- [ ] **Keine ausdrückliche Verengung:** Es gibt keinen Cast, der eine breite Zahl in eine schmale umwandelt. `as` wandelt Einheiten, Referenzen und Boxen um, aber keine Zahl in eine andere, und eine Umwandlungsfunktion wie `i32(x)` ist nicht umgesetzt; ein Wert, der nicht passt, ist deshalb ein Fehler ohne Ausweg.


- [ ] **`return` in `try`:** `try { return 1; } finally { … }` scheitert an der IR-Prüfung („Terminator must be last in its block“). Betrifft `defer` mit vorzeitigem `return`. Ein `try` hat keinen eigenen Listener: der Rumpf und der `finally`-Block werden als gewöhnliche Blöcke übersetzt, sodass `finally` beim Durchfallen am Ende läuft, bei einem vorzeitigen `return` aber hinter dem Terminator stünde. `BodyCompilation.RunsOnTheWayOut` hält den `finally`-Block bewusst von der Reachability-Prüfung aus, damit der Fehler gemeldet wird, statt den Block stillschweigend zu verschlucken.



