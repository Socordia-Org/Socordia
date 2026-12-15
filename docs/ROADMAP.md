# Socordia – Roadmap

Stand: 2026-12-15 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (6 offen), den Projektdateien der geklonten Repos und der SDK-Analyse (Phasen 14–33).

Die übrigen Repos der Organisation (VSCode-Extension, learn, learn-solution, socordia-templates, socordia-org.github.io, Proposals) haben **keine offenen Issues**. Die Upgrades dieser Repos (Zielframework, NuGet-Pakete) sind abgeschlossen und in [implemented.md](./implemented.md) dokumentiert.

---

## Phase 4 – Offene Issues (Socordia-Org/Socordia)

Sortiert nach Bereich. Die Issues mit „is implemented“ im Titel sind teilweise Tracking-Issues, die nach Prüfung geschlossen werden können.

### 4.1 Sprachfeatures (Compiler)

- [ ] #182 Define multiple variables with one single line (Feature)
  - `let (x, y) = p;` arbeitet über `Deconstruct` (siehe [implemented.md](./implemented.md#phase-4--umgesetzte-sprachkonstrukte-aus-roadmapmd)). Was fehlt, sind die beiden anderen Formen des Issues:
    `let (x, y) = (1, 2);` (Tupel-Ausdruck, siehe „Bekannte Fehler“) und `let (x, y) = 42;` (beide Namen mit demselben
    Wert) — beide melden noch einen Fehler.
- [ ] #183 Is Pattern for ranges (Feature)
- [ ] #218 working unit of measure types
  - Stand nach unit_group-Arbeit: Einheiten in Socordia.Base (SI) sind mit Gruppen verknüpft; Gruppen als Typ und Umrechnung auf die Basiseinheit laufen (Test `UnitGroup_ConvertsToBaseUnit`). Das Issue selbst bleibt offen, bis `Measurement::Parse` und der Module-Initializer umgesetzt sind.
  - Geprüft (Stand dieses Commits): Ein Literal `11<kg>` bricht in der IR-Prüfung ab (`Argument 0 must match the parameter type`). `Measurement::Parse` und ein Module-Initializer existieren nicht. Offen.
  - Ursachenanalyse: Der Typ der Einheit (CollectUnitsListener) und der .ctor(this, value) sind konsistent (beide valueType aus node.Type). CreateUnitLiteral ruft unit.FindMethod(".ctor") ohne Überladungsprüfung auf und konvertiert den Wert mit ConvertInst nach valueField.Type. Der fehlschlagende Aufruf ist noch nicht im IR isoliert; das ist der nächste Schritt.
  - Noch offen: Parse-Symbol pro Einheit, Registrierung im Module-Initializer, Measurement::Parse.
- [ ] #217 add metrices

### 4.2 Sprachkonstrukte (offen)

Die abgehakten Punkte stehen in [implemented.md](./implemented.md#phase-4--umgesetzte-sprachkonstrukte-aus-roadmapmd).

- [ ] #198 classes, structs, unions are implemented
  - Klassen und Structs laufen (Felder, Constructoren, Methoden, Wertkopie: `StructValueTypeTests`, `FieldAccessTests`).
  - `union Name(T1, T2);` parst und wird ausgegeben (siehe [implemented.md](./implemented.md#union-of-existing-types-201-aus-roadmapmd));
    die Memory-Union-Form `union Name { … }` mit überlappenden Feldern (`FieldOffset`) ist ebenfalls umgesetzt.
  - [ ] Mustervergleich (`switch`) über Socordia-DUs
  - [ ] Abgleich mit C#-Union-Metadaten (Attribute, Signaturen) als Testgruppe
  - Hinweis: Die C#-`case`-Syntax ist im .NET-11-SDK noch nicht verfügbar. Socordia behält seine eigene Syntax (`type X = | Name(feld: typ)`).

### 4.3 Infrastruktur und Tooling

- [ ] #215 Compiler debugging options

## Hinweise

- Abgehakte Punkte stehen in [implemented.md](./implemented.md); diese Datei führt nur noch die offenen.
- Die Issue-Zusammenfassung stammt von den Titeln. Die Beschreibungen wurden nicht einzeln gelesen.

## Phase 5 – Compiler-Kompatibilitätstests (in Arbeit)

- [ ] **Offen:** src/SocordiaC und Socordia.Build.Tasks referenzieren LanguageSdk.Templates.Core über einen relativen Pfad außerhalb des Repos (..\..\..\LanguageSdk.Templates). Das ist nicht portabel. Der Fork muss als Paket veröffentlicht oder per Submodule eingebunden werden.
- [ ] Metadaten-Vergleich mit einer C#-Referenz (Typen, Methoden, Signaturen) als zweite Testgruppe.
- [ ] IL-Vergleich mit einem Disassembler (z. B. ICSharpCode.Decompiler) als dritte Testgruppe.
- [ ] Regressionstests für out-Parameter, globale Variablen, Klassen und SdkSample/program.scs (offen, siehe Priorität 1).

## Phase 6 – Unit-of-Measure-Konvertierungsregeln (umgesetzt, vier Punkte offen)

Bezug: #218 (working unit of measure types, offen). Die Unit-Typen selbst (#197) sind umgesetzt.

Ziel: Der Nutzer definiert Regeln, wie eine Unit in eine andere umgerechnet wird. Gibt es für einen Wechsel keine
Regel, ist das ein Typfehler — es gibt keine stille Umwandlung.

Eine Unit ist ein `Measure`-Typ um einen Zahlenwert (`CollectUnitsListener`). Regeln stehen in einem `rules for`-Block,
jede Regel wird zu einer `CompilerGenerated`-Methode `ConvertTo<Ziel>`:

```sc
unit cm of f64;
unit m of f64;

rules for m {
    to cm(x: unit m): unit cm { return x * 100; }
}
```

Umgesetzt, jeweils mit Test belegt:

- **Syntax und Ausgabe der Regeln:** `to`/`from` (`RulesForDeclarationParser`), eine Methode `ConvertTo<Ziel>` je
  Regel (`ConversionRule_CreatesGeneratedConvertMethod`, `ConversionRule_ConvertsToTargetUnit`).
- **Aufruf im Operator:** `1 cm + 2 m` ergibt 201 cm (`MixedUnitAddition_ConvertsWithRule`).
- **Transitivität:** Fehlt die direkte Regel, verkettet der Compiler über Zwischen-Units; `1 cm + 1 km` ergibt
  100 001 cm (`TransitiveConversion_ChainsRulesThroughMiddleUnit`).
- **Fehlende Regel ist ein Fehler** — beim Operator (`MixedUnitAddition_WithoutRule_IsCompilerError`) wie bei der
  Zuweisung (`UnitAssignment_Mismatch_ReportsTypeMismatch`).
- **Rechnen innerhalb einer Unit:** `+`/`-` zwischen gleichen Units arbeiten auf dem Rohwert
  (`SameUnitAddition_AddsRawValues`), `unit * Zahl` skaliert ihn (`UnitScalarMultiplication_ScalesRawValue`).
- **Cast:** `<ausdruck> as unit <einheit>` (`CastExpression_ConvertsToNamedUnit`).
- **Zusammengesetzte Units aus einer Operation:** `a * b` mit zwei Units ergibt die zusammengesetzte Unit. Gleiche Namen
  falten ihre Potenz: `m * m` ist `m²` (`M2`), derselbe Typ wie `12<m*m>` und `unit m²`; verschiedene Units bilden den
  `_Times_`-Namen (`m * s` ist `M_Times_S`). In der Bibliothek trifft `cm * cm` die deklarierte `cm²` samt ihrer Regel
  (`MultiplyingTwoUnits_ComposesTheResultType`, `BaseSquare_FromAProduct_IsTheDeclaredSquare`). Details in
  [implemented.md](./implemented.md#zusammengesetzte-units-aus-einer-multiplikation-231-aus-roadmapmd).
- **Grenzen der Unit:** ein Offset über die Grenzen ist ein Fehler (`UnitBounds_AreReported`,
  `UnitOffset_WithNumber_KeepsUnit`).
- **Bibliotheksgrenze:** Regeln einer referenzierten Bibliothek gelten im Konsumenten
  (`ConversionRuleFromReferencedLibrary_IsUsedByConsumer`, `MassAndTimeRules_FromReferencedLibrary_AreUsedByConsumer`).
- **Parameter:** `func measure(x: unit cm) -> none { }` kompiliert; der frühere `NullReferenceException` bei
  `unit cm` als Parametertyp tritt nicht mehr auf.

Offen:

- **Mehrdeutige Pfade sind noch kein Fehler.** Bei gleich langen Wegen gewinnt der erste; ADR 0003 (Folge 6) verlangt
  einen Fehler. Es gibt dafür keinen Test.
- **Casts zwischen Unit und Nicht-Unit** sind nicht möglich: `1 as unit m` meldet „Cannot cast 'Int32' to 'M'“.
- **Zusammengesetzte Units (`km/h`):** Literal, Typ und Multiplikation laufen (`ParsingUtils.CompositeUnitName`,
  `CompositeUnitCollector`, `MultiplyingTwoUnits_ComposesTheResultType`). Offen bleibt die **Division** zweier Units
  (`a / b`): sie bildet noch keinen `_Per_`-Typ, obwohl der Parser die Schreibweise schon kennt.
- **Genauigkeit:** `double` oder `decimal` ist nicht entschieden; `decimal` steht seit #220 als primitiver Typ bereit.

Entschieden (siehe [ADR 0003](./adr/0003-unit-conversion-rules.md)): Regeln sind transitiv und beliebige Funktionen,
nicht nur Faktoren; eine Umkehrung gilt nur, wenn sie mit `from` angegeben ist; eine fehlende Regel und ein
mehrdeutiger Pfad sind Fehler.

## Phase 7 – Vordefinierte Einheiten in der Standardbibliothek (umgesetzt, `px` offen)

Ziel: Einheiten, die ohne eigene Deklaration nutzbar sind.

**Umgesetzt — Default-Imports.** Die Basisbibliothek wird standardmäßig importiert: `Socordia.Base`,
`Socordia.Base.Units`, `Socordia.Base.Macros` und `Socordia.Base.Mixins`. Ein Programm, das sie referenziert, nutzt
deren Einheiten, Regeln, Makros und Mixins ohne `import` und ohne `--reference-namespace`;
`--no-default-imports` (`DriverSettings.NoDefaultImports`) schaltet das ab. Tests:
`BaseUnit_IsUsableWithoutImport`, `NoDefaultImports_HidesBaseUnits`, `DefaultImportTests`.

Abweichend vom ursprünglichen Plan heißt der Namespace `Socordia.Base`, nicht `std`.

**Umgesetzt — Einheiten, Regeln und Präfix-Automatik.** In `Socordia.Base/Units` deklariert, in Familien
(`unit_group`) organisiert und mit `rules for`-Blöcken (auch in der Richtung `from`, siehe `Time.scs`). Vielfache
Einheiten (`kW`, `cm`, `mg`, `GHz`, `kWh`, `mAh`, …) brauchen keine Deklaration mehr: eine Familie trägt `prefixed`,
und der Compiler baut Typ und Regeln aus Präfix und Rest-Einheit. Details, Entscheidungen und Grenzen stehen in
[implemented.md](./implemented.md#präfix-automatik-für-unit-namen-230-aus-roadmapmd) und
[ADR 0004](./adr/0004-prefixed-unit-names.md).

Die Familien: Länge (`m`, imperial, astronomisch), Fläche, Volumen, Masse, Zeit, Stromstärke, Spannung, Leistung,
Energie (`J`, `Wh`, `cal`), Kraft, Druck, Widerstand, Frequenz, Temperatur, Stoffmenge, Lichtstärke, Ladung (`C`,
`Ah`), Datengröße (`bit`, `B`, `KiB`…`TiB`), Winkel und Pixel (`px`, ohne Regel zur Länge). Tests:
`UnitGroup_ConvertsToBaseUnit`, `PrefixedUnit_NeedsNoDeclaration`, `BasePrefixedUnit_IsUsableAndConverts`,
`BaseUnitGroupNames_AreUsableInAConsumer`.
Das Pixel, der Unit-Marker und die Gruppennamen in importierenden Modulen sind in
[implemented.md](./implemented.md#unit-gruppen-als-typnamen-in-importierenden-modulen-233-aus-roadmapmd) abgehakt.

**Offen:**

- **Paket-Build der Basisbibliothek.** `Socordia.Base.scsproj` baut gegen das veröffentlichte `Socordia.Sdk/0.2.0`,
  dessen Compiler `prefixed` noch nicht kennt. Bis ein neues SDK-Paket erscheint, bauen nur die Tests die Bibliothek
  mit dem lokalen Compiler (`CompilerRunner.BaseLibrarySources`).
- Die Regeln selbst hängen an Phase 6 und deren vier offenen Punkten.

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
- Nullable Referenztypen (`T?`, `?.`, `??`, `??=`) und **`notnull`-Durchsetzung**: `notnull` wird derzeit nur als
  `NullableAttribute`-Metadatum emittiert; Typargumente und Zuweisungen werden noch nicht gegen Nullbarkeit geprüft.
  Geplant sind nullable Typangaben mit Flussanalyse, Null-Operatoren (`?.`, `??`, `??=`) und die Ablehnung nullable
  Referenztypen als Typargument für `notnull`-Constraints.
- Iteratoren (`yield return`, `yield break`).
- Records mit `with`-Ausdruck und Primärkonstruktor.
- Indexer (`this[int i]`).
- `using`-Deklaration ohne Block für `IDisposable`.
- Bereiche und Indizes (`..`, `^1`).
- Varianz bei Generics (`in`/`out`).
- Generische Unions (`union Option<T>(...)`). Enums sind bewusst nicht generisch.
- Default-Methoden in Interfaces.
- `ref struct`, `Span<T>`, `ref`-Locals.
- `readonly struct` und `readonly`-Member.
- Operatorüberladung allgemein. Vorhanden sind Unit-Arithmetik und die Operator-Deklaration (`operator func add(lhs, rhs)` in `implement` wird zu `op_Addition`), und ein Operator ist aus dem Quelltext aufrufbar (siehe #209).
- Attribute mit Parametern und Laufzeit-Zugriff (Reflection).
- `catch` mit `when`-Filter.
- Benannte Tuple-Elemente (`(x: 1, y: 2)`).

Offen (noch nicht entschieden):
- Reihenfolge. Die Wiederherstellungen sollten vor den Neuerungen stehen, weil die Tests darauf aufbauen.

## Phase 13 – Mixins (Schritte 1 bis 5 umgesetzt, Rest offen)

Die Schritte 1 bis 5 sind umgesetzt und in [implemented.md](./implemented.md#mixins--phase-13-schritte-1-bis-5-aus-roadmapmd) beschrieben.

Ziel: Ein Typ bindet Mixins mit `includes` ein, und Nutzer deklarieren eigene Mixins mit `mixin`. Die Sprache selbst ist in `learn/mixins.md` dokumentiert (Syntax, Grammatik, Expansionsschritte, Diagnosen, Standardmixins); hier steht die Umsetzung.

Ausgangslage: `includes` ist seit langem dokumentiert, im Compiler aber unbekannt – `TokenType` kennt weder `mixin` noch `includes`. Einziges Überbleibsel ist `CommonIR.GenerateGetHashCode`, das nirgends aufgerufen wird.

Die Phase baut auf [Phase 11 – Macros](#phase-11--macros-geplant) auf: Mixin-Parameter nutzen dieselben Kinds (`expr`, `name`, `type`, `block`) wie Makro-Parameter, und Mixin-Quelltext reist wie Makro-Quelltext über `MacroLibAttribute` in referenzierten Bibliotheken.

- **Schritt 5 – Standardmixins** ist umgesetzt; was die Mixins erzeugen, welche Platzhalter der Expander dafür kennt
  und wie der Transport in eine referenzierte Bibliothek läuft, steht in
  [implemented.md](./implemented.md#mixins--phase-13-schritte-1-bis-5-aus-roadmapmd).

Offen aus den abgeschlossenen Schritten:
- Offen aus Schritt 4: der Sprung **auf** einem generierten Mitglied, wenn das Mixin aus einer referenzierten Bibliothek kommt. Sein Quelltext reist als Zeichenkette im `MacroLibAttribute` der Assembly; es gibt also keine Datei, in die der Editor springen könnte. Hover zeigt für diesen Fall Signatur und `From mixin 'Name'`. Für ein Mixin, das im Projekt selbst liegt, springen Hover und Definition zur Deklaration, ebenso der Name in `includes`.

Offen (noch nicht entschieden):
- Ob `requires` auch Signaturen prüft (Mitglied vorhanden) oder zunächst nur Schnittstellen.
- Ob generische Mixins auch `where`-Constraints auf ihren Typparametern erhalten sollen; Typparameter und
  Typargumente (`mixin Foo<T>`, `includes Foo<i32>`) sind umgesetzt.
- Reihenfolge gegenüber [Phase 12](#phase-12--sprachfeatures-für-vollständige-net-nutzung-geplant): Mixins brauchen keine Member-Zugriffe zur Laufzeit, sind also unabhängig. Sinnvoll ist Schritt 1–3 direkt nach den Makros, Schritt 5 erst, wenn Klassen Ausgabe erzeugen (siehe „Bekannte Fehler“).

## Phase 14 – SDK-Release und Self-Hosting-Build der Basisbibliothek (geplant)

Ziel: Das MSBuild-SDK selbst veröffentlichen und die Basisbibliothek mit dem eigenen Compiler bauen.

- Release-Workflow für das Paket `Socordia.Sdk` (`Socordia.Build.Tasks/Socordia.Sdk.csproj`, Paketversion aus GitVersion); Paketversion und Compilerstand zusammenziehen.
- Self-Hosting-Roundtrip: neues SDK-Paket veröffentlichen, `Socordia.Base.scsproj` von `Socordia.Sdk/0.2.0` auf die neue Version umstellen und damit bauen. Schließt den offenen Punkt „Paket-Build der Basisbibliothek“ aus [Phase 7](#phase-7--vordefinierte-einheiten-in-der-standardbibliothek-umgesetzt-px-offen).
- Repository-URL im Paket (zeigt auf `furesoft/compiler-test`) auf `Socordia-Org/Socordia` bereinigen; `Socordia.Runtime.dll`-HintPath und Paketversion prüfen.

Abhängigkeit: keine; Grundlage für alle SDK-Phasen (die Optionen müssen im veröffentlichten Paket landen).

## Phase 15 – CI- und Release-Workflows modernisieren (geplant)

Ziel: Die Workflows bauen und veröffentlichen den aktuellen Stand.

- `tests.yml` und `release.yml` installieren `.NET 9.0.x`; das Projekt zielt auf `net11.0` (`Directory.Build.props`). Auf die passende SDK-Version umstellen.
- Release-Artefaktnamen `Backc-$tag-$target` aus der Backlang-Zeit bereinigen und an Paket-/CLI-Namen (`scc`, `Socordia`) anpassen.
- Release veröffentlicht die NuGet-Pakete (`Socordia.Sdk`, Compiler, Runtime, Analyzer) aus dem Tag; Upload-Schritt prüfen (`/**/*.nupkg`).
- CI baut die Basisbibliothek mit dem lokalen Compiler (siehe Phase 5) und führt den Template-Rauchtest (Phase 16) aus.

Abhängigkeit: Phase 14 (was veröffentlicht wird).

## Phase 16 – Templates und Projektvorlagen (geplant)

Ziel: `dotnet new` liefert ein sofort baufähiges Projekt.

- `socordia-templates`: Console-Template auf `TargetFramework` `net11.0` und Quelldatei `program.sc` → `program.scs` umstellen (`DefaultLanguageSourceExtension` in `Socordia.Core.props` ist `.scs`).
- Library-Template (`Class1.scs`, `Library1.scsproj`) und `socordia-templates`-README gegenprüfen; Template-Identitäten/Namen konsistent halten.
- Veraltete Anleitung in `Socordia/src/README.md` (`dotnet new lsdk -l:Backlang -ext:.back`) durch die aktuelle `dotnet new`-Nutzung ersetzen.
- CI-Rauchtest: Template installieren, `dotnet new console`, `dotnet build` (und `dotnet run`) prüfen.

Abhängigkeit: Phase 14 (SDK-Paketversion, die das Template referenziert).

## Phase 17 – Diagnose-Steuerung im Build (geplant)

Ziel: MSBuild-übliche Steuerung von Warnungen und Fehlern im Compiler-Build.

- `TreatWarningsAsErrors`, `WarningsAsErrors` und `NoWarn` aus den Projekt-/SDK-Eigenschaften in `SocordiaBuildTask` → `DriverSettings` durchreichen; in `Socordia.CoreCompile.targets` verdrahten.
- CLI-Optionen `--warn-as-error` und `--nowarn` in `DriverSettings`/`Program.cs`.
- Severity-Anhebung auf Compiler- und Analyzer-Meldungen (`PrintErrorsStage` und `AnalyzerRunner.ToMessage`) anwenden, bevor `Log.LogError`/`Log.LogWarning` fällt.
- Tests in `BuildTaskTests`/`CompilerCompatibility.Tests` für alle drei Eigenschaften (Warnung → Fehler, unterdrückte ID).

Abhängigkeit: keine.

## Phase 18 – Diagnose-Unterdrückung in der Sprache (geplant)

Ziel: Einzelne Meldungen lokal abschalten, ohne projektweites `NoWarn`.

- Syntax festlegen: `#pragma warning disable/restore` oder Annotation `@Suppress("SOC…")`; Kollision mit `#` (Makro-Aufruf) beachten, daher ggf. Annotation wählen.
- Parser/AST für die Unterdrückung; wirksame IDs und Gültigkeitsbereich (Datei, Block, Deklaration) festlegen.
- Anwendung in `PrintErrorsStage` und im LSP (`DiagnosticsFilter`), dabei bleiben `.editorconfig`-Severities führend.
- Tests: unterdrückte Diagnose verschwindet, nicht unterdrückte bleibt, Makrosyntax bleibt unberührt.

Abhängigkeit: Phase 17 (gemeinsame Diagnose-Pipeline).

## Phase 19 – XML-Dokumentation erzeugen (geplant)

Ziel: `DocComment` als `.xml`-Datei neben der Assembly ausgeben, wie in C#.

- Option `--documentation` in `DriverSettings`; MSBuild-Eigenschaft `GenerateDocumentationFile` in `Socordia.CoreCompile.props/targets` und im Task durchreichen.
- `DocComment` (wird in `Parser.ParsePoints.cs` am `Declaration` gespeichert) für Typen, Member und Parameter in ein XML-Dokument schreiben; eigener Stage oder Erweiterung von `SaveModuleStage`.
- Namen/IDs nach MSBuild-Konvention (Member-ID) bilden; Tests prüfen erzeugte XML.
- Mit LSP-Hover (`LSP/Core/DocComments.cs`) abgleichen.

Abhängigkeit: keine.

## Phase 20 – TargetFramework und Assembly-Metadaten (geplant)

Ziel: Das TFM kommt aus dem Projekt statt aus einer Konstante.

- `Driver.SetAttributes` schreibt hart `TargetFrameworkAttribute(".NETCoreApp,Version=v9.0")`; Option `--target-framework` und MSBuild-Property `$(TargetFramework)` (`SocordiaBuildTask`/`Socordia.CoreCompile.targets`) durchreichen und die richtige `.NETCoreApp,Version=v…`-Zeichenkette bilden.
- Weitere Metadaten prüfen: `AssemblyName`/`RootNamespace`, Assembly-Version aus `$(Version)`, `InformationalVersion`.
- Test in `BuildTaskTests`: die erzeugte Assembly trägt das Projekt-TFM (`net11.0`).

Abhängigkeit: Phase 14 (Paket); Grundlage für Phase 21/22.

## Phase 21 – Multi-Targeting und Referenz-Assemblies (geplant)

Ziel: `TargetFrameworks` und echte Reference-Assemblies unterstützen.

- `Socordia.OuterBuild.targets` kennt heute nur `Publish`; Cross-Targeting-Dispatch für `Build`, `Pack` und `Test` prüfen/ergänzen.
- Implementierungs- und Referenz-Assembly trennen; `CoreCompile.targets` kopiert derzeit die Implementierungs-DLL nach `refint/`. Compiler-Option `--emit-ref` planen.
- Tests mit `TargetFrameworks` und einer Referenz auf eine Library (Metadaten/IL-Grenze).

Abhängigkeit: Phase 20 (TFM-Metadaten).

## Phase 22 – Deterministische Builds und Assembly-Signierung (geplant)

Ziel: Reproduzierbare Ausgaben und stark benannte Assemblies.

- Optionen `--deterministic` und `--key-file`/Signing; `AssemblyOriginatorKeyFile` steht bereits in den `CoreCompileInput`s, wird aber nicht ausgewertet.
- Deterministischer MVID/Zeitstempel und stabile Member-Reihenfolge (Cilica-Fähigkeiten prüfen).
- MSBuild-Eigenschaften `Deterministic`, `SignAssembly`, `AssemblyOriginatorKeyFile` im Task durchreichen.
- Test: zwei Builds liefern byte-identische Assembly.

Abhängigkeit: Phase 20.

## Phase 23 – Compiler-Server und inkrementelle Kompilierung (geplant)

Ziel: Wiederholungsbuilds und Editor-Analysen ohne vollständige Neukompilation.

- Compiler-Prozess/-Server mit Cache je Datei/Syntaxbaum; `SocordiaBuildTask` nutzt ihn optional.
- LSP-`DocumentParser` und Compiler-Cache teilen (heute parst der Editor getrennt, der Build kompiliert immer alle Quellen neu).
- Analyzer nur für geänderte Dokumente ausführen.
- Test/Messung: Build mit einer geänderten Datei kompiliert nicht alles neu.

Abhängigkeit: keine; nutzt Phase 17/19.

## Phase 24 – scc-CLI ausbauen (geplant)

Ziel: Aus dem Datei-Compiler ein vollständiges Werkzeug machen.

- `scc check` (Validierung/Analyzer ohne Ausgabe), `scc format` (Formatter-Logik aus `LSP/Handlers/DocumentFormattingHandler.cs` wiederverwenden), `scc run`, `scc watch`, `scc doc`, `scc repl`, `scc --version`.
- Optionen aus Phase 17/19/20 (`--nowarn`, `--documentation`, `--target-framework`) teilen.
- Exit-Codes und maschinenlesbare Ausgabe (`--error-format json`) festlegen.

Abhängigkeit: Phase 17, 19, 20.

## Phase 25 – Semantisches Modell für Analyzer (geplant)

Ziel: Analyzer können Typen und Symbole auflösen, nicht nur Text und AST.

- `AnalysisContext` (`Socordia.Analyzers.Api/IDiagnosticAnalyzer.cs`) um Typauflösung und Symbolliste erweitern (Mitglieder, Felder, Signaturen, Unit-Typen).
- Compiler und LSP versorgen das Modell aus derselben Quelle (`SocordiaC/Compilation/Utils*`, `KnownTypes` bzw. `LSP/Core/SymbolResolver.cs`).
- API rückwärtskompatibel halten; Tests in `LSP.Tests`.
- Einstiegspunkt für Phase 26 und 27.

Abhängigkeit: keine.

## Phase 26 – Weitere Built-in-Analyzer (geplant)

Ziel: Mehr Fehler früh im Build statt zur Laufzeit.

- Regeln auf dem semantischen Modell: unbenutztes Feld/Typ, konstante Bedingung, Unit-Mismatch, „async ohne await“ (nach Phase 9), fehlende `notnull`-Prüfung (nach Phase 12).
- Jede Regel mit Code-Fix, der im Editor und Build wirkt; IDs in `Socordia.Analyzers.BuiltIn/BuiltIn.cs` eintragen.
- `.editorconfig`-Kategorie/Severity und Tests je Regel; LSP-`BuiltIn`-Liste und Compiler (`AnalyzerRunner`) bleiben synchron.

Abhängigkeit: Phase 25; einzelne Regeln an Phase 9/12.

## Phase 27 – Analyzer-Pakete, Templates und NuGet-Konvention (geplant)

Ziel: Drittanbieter können Analyzer und Refactorings paketieren.

- `dotnet new`-Templates für Analyzer- und Code-Fix-Projekte (Verträge: `IDiagnosticAnalyzer`, `ICodeFixProvider`, `IRefactoringProvider`).
- Doku der NuGet-Konvention `analyzers/socordia/`, die `SocordiaBuildTask.PackageAnalyzers()` bereits filtert; `ResolvedAnalyzers` im SDK-Target verdrahten.
- Schema für `<SocordiaAnalyzer>` in `Rules/Socordia.ProjectItemsSchema.xaml` ergänzen.

Abhängigkeit: Phase 25 (stabile API).

## Phase 28 – Source-Generatoren (geplant)

Ziel: Compile-Zeit-Codeerzeugung aus Annotationen, unabhängig von Makros und Mixins.

- Generator-Vertrag analog zu `IDiagnosticAnalyzer` (Assembly mit `ISourceGenerator`); Laden über Projekt-Item/NuGet.
- Ausführung in `Driver.Compile` vor `ValidationStage` (nach Mixin-Expansion und Lowering einplanen); generierte Dateien in `DebugLocations`/Diagnosen sichtbar machen.
- Erster Generator als Beispiel (z. B. `@Serializable`), Test über eine Assembly-Grenze.

Abhängigkeit: Phase 25/27 (API und Ladeinfrastruktur).

## Phase 29 – Socordia.Runtime ausbauen (geplant)

Ziel: Laufzeitbausteine für neue Sprachfeatures und die Standardbibliothek.

- `Result<T>`/`Sealed<T>` um Kombinatoren und `Option<T>` ergänzen; Fehler-/Null-Semantik mit Phase 12 abstimmen.
- Hilfstypen für `async`/`await` (Phase 9), Spans/Slices und Bounds-Checks, String-Interpolation.
- Attribute/Templates konsolidieren, API-Doku und Tests.

Abhängigkeit: Phase 9/12 bei Bedarf; sonst unabhängig.

## Phase 30 – Socordia.Base ausbauen (geplant)

Ziel: Die Standardbibliothek über die vorhandenen 20 Mixins hinaus erweitern.

- Collections/Iteratoren, JSON, Datei-I/O, Assertions für Tests; weitere Mixins nach dem Muster `Socordia.Base/Mixins/*.scs`.
- Paket-Build der Basisbibliothek über das neue SDK (Phase 14) automatisieren.
- Bibliotheksgrenze mitprüfen: Makros, Mixins und Units reisen über `MacroLibAttribute`/`MeasureAttribute`; Tests über eine Assembly-Grenze.

Abhängigkeit: Phase 14 (Paket-Build), Phase 12/29 bei Sprachbezug.

## Phase 31 – Echter Debugger (geplant)

Ziel: Breakpoints, Stepping und Locals auf der kompilierten .NET-Assembly.

- Den `MockRuntime` im Debug-Adapter (`VSCode-Extension/DebugAdapter`) durch einen echten Runner ersetzen; Socordia emittiert IL mit PDB (`DebugSymbols` in `SaveModuleStage`).
- DAP-Anfragen `launch`, `setBreakpoints`, `stackTrace`, `scopes`, `variables`, `next`, `continue` auf Basis von PDB und Quelldateien umsetzen.
- Build vor dem Launch (wie `dotnet run`) und Tests/Handprobe mit einem Fixture.

Abhängigkeit: PDB-Qualität aus Phase 19/20; `DebugLocations.cs` existiert.

## Phase 32 – Test-Runner-Integration (geplant)

Ziel: Socordia-Tests über `dotnet test` und im Editor ausführen.

- Test-Attribut (`@Test`/`@TestCase`) oder Adapter-Auswahl klären; Test-Framework in `Socordia.Base`/Runtime.
- `dotnet test`-Adapter (VSTest/Microsoft.Testing.Platform) oder eigener `scc test`; LSP-CodeLens/Test-Explorer.
- Mindestens ein Beispielprojekt mit Entdeckung und Ausführung.

Abhängigkeit: Phase 30 (Assertions), Phase 24 (CLI).

## Phase 33 – LSP-Ergänzungen (geplant)

Ziel: Editorerlebnis vervollständigen; der LSP deckt bereits Semantic Tokens, Inlay-/Inline-Hints, Call-/Type-Hierarchy, CodeLens, Folding, Rename, Formatierung und die 18 Diagnosen mit Code Fixes ab.

- Vervollständigung in Doku-Kommentaren, Cross-Assembly-Rename, „Go to Base“; Code-Fixes für alle Analyzer aus Phase 26.
- Formatter/Refactorings aus dem LSP mit Phase 24 teilen (eine Implementierung für CLI und Editor).
- `CompileDesignTime`/`MscCommandLineArgs` in `Socordia.ProjectSystem.targets` ist ein Stub; VS-Design-Time-Build versorgen.

Abhängigkeit: Phase 24 (geteilte Formatierung), Phase 25 (Analyzer).

## Bekannte Fehler (Compiler)

Behobene Fehler stehen mit ihrer Begründung in [implemented.md](./implemented.md#compiler-fehler-behoben-aus-roadmapmd).

- [ ] **Property ohne Metadaten-Eintrag:** Eine Property wird über ihre Accessoren (`get_X`, `set_X`) emittiert, aber nicht als Property-Zeile in den Metadaten: `Cilica.AsmIO.PropertyDef` hat nur einen internen Konstruktor, und `TypeDef` bietet keine Methode, eine Property anzulegen. Für Socordia-Code ist die Property vollständig nutzbar; ein C#- oder Reflection-Consumer sieht nur `get_X`/`set_X`. Behoben werden kann das erst mit einer öffentlichen API in Cilica.

- [ ] **Keine Zero-Extension unsignierter Ganzzahlen:** Der Emitter von Cilica kann `u8`, `u16` und `u32` nicht in einen breiteren Ganzzahltyp erweitern; der Versuch endet in „Operation is not valid due to the current state of the object“. `ImplicitTypeCastTable.CanEmitWidening` bietet diese Umwandlung deshalb gar nicht erst an: `let wide: i64 = small;` mit `small: u32` meldet „Type mismatch“, und `u8 + i16` meldet „they have no common type“. In die Fließkommatypen (`f32`, `f64`) funktioniert die Erweiterung. Behebbar erst mit einer Korrektur in Cilica.
- [ ] **Keine ausdrückliche Verengung:** Es gibt keinen Cast, der eine breite Zahl in eine schmale umwandelt. `as` wandelt Einheiten, Referenzen und Boxen um, aber keine Zahl in eine andere, und eine Umwandlungsfunktion wie `i32(x)` ist nicht umgesetzt; ein Wert, der nicht passt, ist deshalb ein Fehler ohne Ausweg.


- [ ] **`return` in `try`:** `try { return 1; } finally { … }` scheitert an der IR-Prüfung („Terminator must be last in its block“). Betrifft `defer` mit vorzeitigem `return`. Ein `try` hat keinen eigenen Listener: der Rumpf und der `finally`-Block werden als gewöhnliche Blöcke übersetzt, sodass `finally` beim Durchfallen am Ende läuft, bei einem vorzeitigen `return` aber hinter dem Terminator stünde. `BodyCompilation.RunsOnTheWayOut` hält den `finally`-Block bewusst von der Reachability-Prüfung aus, damit der Fehler gemeldet wird, statt den Block stillschweigend zu verschlucken.



