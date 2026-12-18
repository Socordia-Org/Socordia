# Bootstrap-Plan: Socordia in Socordia neu schreiben

Stand: 2026-12-18 · Grundlage: Quelltext von `Socordia/src` (441 `.cs`-Dateien ohne Tests), Proposals-Repo und Probeläufe mit dem gebauten `SocordiaC` (net11.0, Debug).

Ziel: Der Compiler und seine Bibliotheken werden **Projekt für Projekt** in Socordia neu geschrieben, mit den Konstrukten, die Socordia selbst anbietet (Unions, Mixins, Makros, Annotations, `let`/`mut`, `implement`-Blöcke, `none`, Lambdas, String-Interpolation), und nicht als Zeile-für-Zeile-Übersetzung von C#. Am Ende baut der Socordia-Compiler sich selbst.

## 1. Ausgangslage

| Projekt | `.cs`-Dateien | Zeilen | Abhängigkeiten |
| --- | ---: | ---: | --- |
| `Socordia.Runtime` | 32 | 534 | keine |
| `Socordia.Formatting` | 5 | 747 | `CodeAnalysis` (laut csproj) |
| `Socordia.Analyzers.Api` | 25 | 399 | `CodeAnalysis` |
| `Socordia.CodeAnalysis` | 223 | 9 217 | `Cilica.Core`, `MrKWatkins.Ast` |
| `Socordia.Analyzers.BuiltIn` | 37 | 1 752 | `CodeAnalysis`, `Analyzers.Api` |
| `SocordiaC` | 120 | 12 393 | `CodeAnalysis`, `Runtime`, `Analyzers.*`, `Formatting`, `Cilica.Core`, `CommandLineParser`, `Flo` |
| `Socordia.Build.Tasks` (`Socordia.Sdk`) | 1 | 123 | MSBuild |
| `Socordia.Base` | schon `.scs` | – | `Socordia.Runtime` |

Schon in Socordia geschrieben: `Socordia.Base` (Mixins, Makros, Units, Tags) mit `Sdk="Socordia.Sdk/0.2.1"`. Es dient als Vorlage für die `.scsproj`-Dateien der übrigen Projekte.

Nicht Teil dieses Plans: `LSP` und `DebugAdapter` (Repo `VSCode-Extension`) bleiben C#-Konsumenten der Socordia-Assemblies; `CompilerCompatibility.Tests`, `TestProject1` und die `*.Tests` bleiben C# und sind das Orakel.

C#-Konstrukte im bestehenden Code (Treffer, grob) bestimmen, was die Sprache zuerst können muss:

| Konstrukt | Treffer | Socordia-Idiom |
| --- | ---: | --- |
| Lambdas `=>` | 1 307 | Lambdas, umgesetzt |
| LINQ-Aufrufe | 507 | `for`, Pipeline-Operator `\|>`, Makros |
| Typtests `is` | 475 | `match` mit Mustern (Entwurf) |
| `foreach` | 355 | `for x in …` über Sammlungen (fehlt) |
| String-Interpolation | 320 | `"text $name"`, umgesetzt |
| `out`-Argumente | 199 | `out`-Parameter, umgesetzt |
| `??` | 130 | `none`-Operator, `?`-Unpack (Entwurf) |
| `switch` | 109 | `match` (Entwurf) |
| `override` | 103 | umgesetzt |
| `init`/`required` | 68 | Primary Constructor; `required` (Entwurf) |
| `?.` | 60 | `!.` (Entwurf) |
| Operatoren, `await`, Events | 50 / 50 / 32 | umgesetzt |
| `yield return` | 35 | Entwurf (Phase 34) |
| `record` | 41 | Klasse mit Primary Constructor plus Mixins `Equality`, `Copy`, `ToString`, `Deconstruct` |

## 2. Strategie

### 2.1 Modularer Austausch

- Jedes Projekt bekommt neben der `.csproj` eine `.scsproj` mit **gleichem Assemblynamen und gleicher öffentlicher API**. Verweise anderer Projekte schalten über eine MSBuild-Eigenschaft um (`UseSocordia<Projekt>=true`). Damit lässt sich jedes Projekt einzeln tauschen und zurückdrehen.
- Der Compiler, der die `.scs`-Quellen übersetzt, ist immer der **letzte stabile** (Stage 0, siehe Abschnitt 6). Er ist bis zum Ende der C#-Compiler.
- Sobald ein Projekt sein Abnahmekriterium (Abschnitt 4) erfüllt, wird die C#-Variante im selben Commit entfernt. Das entspricht der Repo-Regel „pro Phase ein Commit“, inklusive Eintrag in `docs/ROADMAP.md` und `docs/implemented.md`.

### 2.2 Idiomatisch, nicht übersetzt

Jede Welle folgt diesen Regeln, damit der Code nicht nur „C# in anderer Syntax“ wird:

- **Geschlossene Mengen als `union`** (Tokenarten, Operatoren, Diagnosearten) und `match` statt `is`-Ketten, sobald `match` umgesetzt ist (Proposal `pattern-matching`).
- **Boilerplate über Mixins:** `record` und handgeschriebene `Equals`, `GetHashCode`, `ToString`, `Clone` werden zu `includes Equality, Hashing, ToString, Copy, Deconstruct`.
- **Wiederholung über Makros:** `#assert`, `#unless`, `#guard`, `defer`, `memoize`, `unroll` aus `Socordia.Base/Macros/System.scs`; eigene Makros für wiederkehrende Listener-Muster in `SocordiaC`.
- **Metadaten über Annotations:** `[Keyword("func")]` an `TokenType` wird zu `@Keyword("func")`; Attribute heißen in Socordia durchgehend Annotation.
- **Primary Constructor, `let` und `let mut`:** unveränderlich als Standard, `mut` nur wo nötig.
- **`none` statt `null`**, `Result<T>` aus `Socordia.Runtime` und der `?`-Unpack (Entwurf) statt Ausnahmen für erwartbare Fehler.
- **`implement`-Blöcke** statt `partial`-Klassen (5 Stellen) und für Erweiterungsmethoden (14 Stellen), sobald der Mechanismus feststeht (Open Question).
- **Pipeline `|>`** statt LINQ-Ketten, wo das Ergebnis lesbarer ist.
- Konstrukte, die noch nur als Proposal existieren, werden in der Welle **erst verwendet, wenn sie umgesetzt sind**. Vorher gilt die einfachere umgesetzte Form (z. B. `if`-Ketten statt `match`).

### 2.3 Eine Klasse pro Datei

Jede Klasse, Union, Struct und Enum bekommt eine eigene `.scs`-Datei mit passendem Namen, wie im C#-Teil des Repos. Die Analyzer `SOC013` (Typname passt nicht zum Dateinamen) und `SOC003` (ungenutzter Import) sind dabei eingeschaltet.

## 3. Fehlende Sprachfunktionen

Die Liste stammt aus Probeläufen mit dem gebauten Compiler am 2026-12-18 (jeweils ein kleines `.scs` mit `--output-type Library`). Spalte „Welle“ nennt, ab welcher Welle die Lücke schließen muss.

### 3.1 Blocker: ohne diese lässt sich kein größeres Projekt portieren

| # | Lücke | Beobachtung | Welle | Weg |
| --- | --- | --- | --- | --- |
| G2 | Typtest und `match` | `x is string` und `match`/`switch` im Funktionsrumpf lassen sich nicht parsen. 475 `is`, 109 `switch`. | 2 | Phase 10 der Roadmap (Proposal `pattern-matching`): erst `is`-Typtest mit Bindung, dann `match`-Ausdruck und -Anweisung, dann Vollständigkeitsprüfung. |
| G4 | Bit-Operatoren | **Umgesetzt** für Ganzzahlen: `&`, `\|`, `^`, `<<`, `>>`, `~`, dazu `**` und der Modulo `%`. | 2 | Keine offenen Punkte. |
| G5 | `??` und `T?` | `a ?? b` und `string?` werden nicht geparst. 130 `??`. | 2 | Entscheidung mit Proposals `none-operator` und `postfix-unpack-and-null-conditional`: `??` als Operator für `none`-fähige Typen. |
| G6 | Erweiterungsmethoden und LINQ | **Umgesetzt:** `list.Select(...)`, `Enumerable::Count(l)` und eigene Extension-Methoden über `implement` auf Fremdtypen laufen (Proposal `extension-methods`). 507 LINQ-, 14 Erweiterungsstellen. | 4 | Offen sind nur die Restpunkte des Proposals (Sichtbarkeit über `import`, Mehrdeutigkeit, Primitive als Ziel). |
| G7 | Exceptions als Objekte | **Umgesetzt:** `throw` mit jedem von `System.Exception` abgeleiteten Typ, `catch (e: Typ)` mit Bindung und `finally` (Proposal `exceptions`). Ein String wird nicht mehr geworfen. | 2 | Offen: `throw;` zum erneuten Werfen; danach Proposal `catch-with-when-filter`. |
| G8 | `return` in `try` | **Behoben:** `TryStatementListener` mit `leave` für `return`, `break` und `continue`; `defer` mit vorzeitigem `return` läuft. | 2 | Offen: `return` innerhalb eines `finally`-Blocks. |
| G9 | Annotation-Klassen | **Umgesetzt:** Annotationen einer Klasse, die eine Attributklasse derselben Compilation nutzt, werden nach den Konstruktoren geschrieben, also unabhängig von der Deklarationsreihenfolge. `@AttributeUsage(AttributeTargets::Class)` schreibt den Rohwert des Enum-Members. | Keine offenen Punkte. |
| G10 | `obj` als Zieltyp | `let o: obj = "a"` → „Type mismatch: declared 'obj' but value is 'String'“. | 3 | Implizite Referenzkonvertierung nach `obj` in `ImplicitTypeCastTable`. |

### 3.2 Wichtig, aber mit Umweg

| # | Lücke | Beobachtung | Umweg / Weg |
| --- | --- | --- | --- |
| G11 | Property-Metadaten | Roadmap: Properties tauchen nur als `get_X`/`set_X` auf (Cilica hat keine öffentliche Property-API). C#-Konsumenten (LSP, `init`-Records wie `EditorFormattingOptions`) sehen sie nicht. | **Hartes Tor für Welle 2 und 4:** Cilica um eine öffentliche Property-API erweitern oder per Nachbearbeitung der Metadaten lösen. |
| G12 | Deterministische Builds | Roadmap Phase 22 (blockiert durch Cilica): MVID und Zeitstempel nicht deterministisch. | Stage 2 gegen Stage 3 über normalisierte IL und Metadaten vergleichen statt Byte für Byte (Abschnitt 6). |
| G13 | Verengende Casts | `x as i32` aus `i64` → „Cannot cast 'Int64' to 'Int32'“; Zero-Extension unsignierter Typen fehlt (Roadmap). | Cast-Funktion `i32(x)` oder `as` mit Prüfung; Cilica-Korrektur. |
| G14 | String-Indexer | `s[0]` → „Indexing requires an array or a type with an indexer“; `s.get_Chars(0)` funktioniert. | `Chars`-Indexer als `this[]`-Property auflösen. |
| G15 | Tupel zerlegen | **Umgesetzt:** `let (a, b) = f();` läuft über die Extension-`Deconstruct` in `Socordia.Base/Extensions/Tuples.scs` (2 bis 8 Elemente). | Keine offenen Punkte. |
| G16 | Statische Felder | `static let Names: string[] = [...]` und Zugriff `T::Names` → „Names not found“. Funktionierend: statische Methoden (`U::Twice(2)`). | Statische Feld-Initializer und Zugriff über `Typ::Feld`; bis dahin Modul-Initializer (`@ModuleInitializer`). |
| G19 | Ausdrucks-`if` | `let y = if (c) { 1 } else { 2 };` wird nicht geparst. | Umgesetzt wird stattdessen das Ternary `c ? a : b` (kein Ausdrucks-`if`). Das `?` kollidiert mit dem Postfix-Operator `hello?`, daher Lookahead nötig. |

### 3.3 Kein Blocker, aber für idiomatischen Code gewünscht

Alle als Proposal vorhanden (Status Draft), werden erst eingesetzt, wenn umgesetzt: `pipeline-operator`, `postfix-unpack-and-null-conditional`, `required-members`, `readonly-struct-and-members`, `yield-return-iterators` (35 Stellen; Umweg: Iterator-Mixin oder Listen), `span-and-readonly-span`, `spread-in-collection-literals`, `must-use-attribute`, `named-arguments` (Accepted), `newtype`, `static-abstract-interface-members`.

### 3.4 Geprüft und funktioniert

String-Interpolation (`"v=$n"`), Lambdas als `Func<…>`, generische Klassen und Funktionen, `Dictionary<K,V>`, `List<T>`, `StringBuilder`, `File`-I/O, `!`-Operator, abstrakte Klassen mit `override`, Interface-Dispatch, Basisklassen aus C# (`class X : List<string>`), generische Basisklassen in Socordia, `async func`, Array-Literale und `i32[count]`, `out`-Parameter (Aufruf mit der Variable), `Int32::TryParse`, Unions über Klassen, `while`/`do`/`for … in a..b`, Zeichenliterale.

## 4. Reihenfolge der Wellen

Eine Welle ist abgeschlossen, wenn das Abnahmekriterium der Welle und die allgemeinen Kriterien erfüllt sind:

- Alle Tests von `CompilerCompatibility.Tests` und die `*.Tests` des Projekts laufen grün gegen die Socordia-Variante.
- **Differenztest:** dieselben Eingaben gegen C#-Variante und Socordia-Variante, Ausgaben gleich (Diagnosen, formatierter Text, IL pro Methode).
- Die Analyzer des Projekts selbst (`SOC003`, `SOC005`, `SOC013`, …) melden nichts.
- Öffentliche API unverändert (geprüft über `--emit-ref` und Vergleich der Referenz-Assembly).

### Welle 0 – Vorbereitung

- Projektschalter (`UseSocordia<Projekt>`) und `.scsproj`-Vorlage nach dem Muster von `Socordia.Base.scsproj`.
- C#-Stand als `seed`-Tag einfrieren; ein Release des C#-Compilers wird als **Seed-Compiler** archiviert (NuGet-Tool `scc` in fester Version).
- Differenztest-Harness in `CompilerCompatibility.Tests` (`CompilerRunner` ruft heute nur den C#-Compiler auf; um einen zweiten Pfad erweitern).
- **Spike:** `Socordia.Formatting/BraceLines.cs`, `SpacingMode.cs`, `SingleLineBlockMode.cs` und `EditorFormattingOptions.cs` portieren. Bestätigt die Liste aus Abschnitt 3 und fällt auf, wenn Punkte fehlen.
- Fixtures unter `Fixtures/Features/` für jede Lücke G1–G10 anlegen (zunächst fehlschlagend).

### Welle 1 – Sprachlücken schließen (Tor für Welle 2)

Reihenfolge nach Nutzen und Aufwand: G4 (Bit-Operatoren) → G7 (Exceptions) → G8 (`return` in `try`) → G5 (`??`) → G2 (`is`, danach `match`) → G11 (Property-Metadaten).

Zu jeder Funktion: Proposal anlegen oder aktualisieren (`planned/` → `1.0/` bei Abschluss), Feature in `LanguageFeatures` mit Stufe eintragen, Fixture, LSP-Completion prüfen, `docs/ROADMAP.md` und `docs/implemented.md` pflegen.

### Welle 2 – Pilot: `Socordia.Formatting` (747 Zeilen)

- Reines String-in/String-out (`Formatter.Format`, `FormatFrom`, `PreservesTokens`) plus ein Options-Record und vier Enums. Kleinste Angriffsfläche, aber echte Sprachlogik (Einrückung, Schlüsselwörter, Token-Erhalt). Die Schlüsselwortliste ist dort eine Kopie des Lexers; beim Port auf `TokenType` aus `CodeAnalysis` umstellen.
- Idiome: Options-Record wird Klasse mit Primary Constructor und `includes Equality, Copy`; die drei Enums werden Unions, soweit sie Daten tragen; Whitespace-Regeln als Tabelle statt `switch`-Ketten.
- Abnahme: Formatierungsparität mit dem LSP (`scc format`-Tests) und Idempotenz (`Format(Format(x)) == Format(x)`) auf allen Fixtures.
- Voraussetzung: G4, G7, G11 (der Options-Record wird vom LSP gelesen).

### Welle 3 – `Socordia.Runtime` (534 Zeilen)

- `Result<T>`, `Sealed<T>`, `EventHandlers`, `MixinKinds` und rund zehn Annotation-Klassen. Der Runtime-Verweis ist auch in `Socordia.Base.scsproj` über einen festen `HintPath` verdrahtet; die Umstellung muss das berücksichtigen.
- Idiome: `Result<T>` als Union `Ok(value)` / `Err(error)` mit Mixin `Equality`; Annotation-Klassen als `@AttributeUsage`-Typen.
- Voraussetzung: G9, G10.
- Abnahme: `Socordia.Base` baut gegen die Socordia-Runtime; Mixin-, Unit- und Makro-Tests laufen unverändert.

### Welle 4 – `Socordia.CodeAnalysis` (9 217 Zeilen, in sechs Schritten)

Jeder Schritt ist ein eigener Commit und ein eigener Differenztest.

1. **Kern:** `Core/` (`BaseLexer`, `ErrorID`, `Levenshtein`), `Token`, `TokenType` (als Union plus `@Keyword`-Annotation), `Message`, `MessageSeverity`.
2. **Lexer** (`Lexer`, `NumberLiterals`, `TokenIterator`, `UnitPrefixes`): Differenztest über Tokenströme aller Fixtures.
3. **Parser** (`Parser`, `Parser.Expressions`, `Parser.ParsePoints`, `InterpolatedStringParser`): Differenztest über serialisierte ASTs.
4. **AST** (97 Dateien): Die Klassenhierarchie auf `MrKWatkins.Ast.AstNode<T>` bleibt als Klassen erhalten (Vererbung ist hier das richtige Mittel); Gleichheit, Kopie und `ToString` über Mixins; Typnamen (`SimpleTypeName`, `GenericTypeName`, …) werden eine Union mit `match`.
5. **Makros und Mixins** (`MacroExpander`, `TemplateInstantiator`, `CompileTimeEvaluator`, Mixin-Templates): idiomatisch am stärksten umbaubar, weil die Makro-Sprache selbst Socordia ist.
6. **Validierung** (`Validation/`).

- Voraussetzung: alles aus Welle 1, G6 für die LINQ-Stellen (sonst Pipeline), G14 für den Lexer (`text[i]`), G16 für Tabellen.
- Abnahme: Parser-Roundtrip (`Format(Parse(x))` gleich), AST-Gleichheit auf allen Fixtures, LSP baut und läuft gegen die neue Assembly.

### Welle 5 – `Socordia.Analyzers.Api` (399 Zeilen)

Verträge (`IDiagnosticAnalyzer`, `ICodeFixProvider`, `Finding`, `TextChange`, `DiagnosticDescriptor`) als Interfaces und Records; `EditorConfigReader` und `DiagnosticSeverityResolver` als Funktionen mit `Result<T>`. Abnahme: öffentliche API identisch, `.editorconfig`-Auflösung unverändert.

### Welle 6 – `Socordia.Analyzers.BuiltIn` (1 752 Zeilen, 30 Analyzer)

Ein Analyzer je Commit, in der Reihenfolge der Größe. Zuerst die einfachen (`TrailingWhitespace`, `EmptyBlock`, `ExtraBlankLines`), dann Syntax (`MagicNumber`, `UnsortedImports`), zuletzt die mit Scope-Analyse (`Unused*`, `ShadowedLocal`, `LoopClosureCapture`). Gemeinsame Gerüste (Walker über den AST, Finding-Erzeugung) werden ein Makro oder Mixin. Abnahme: jeder Analyzer meldet auf den `Fixtures/Errors/` genau dieselben IDs und Spannen wie vorher.

### Welle 7 – `SocordiaC` (12 393 Zeilen, in fünf Schritten)

1. **Hilfen:** `KnownTypes`, `KnownAttributes`, `OperatorNames`, `LanguageFeatures`, `LanguageVersion`, `TargetFrameworkVersion`, Tag-/Unit-Tabellen (reine Datenstrukturen, gute Union-Kandidaten).
2. **Scoping und Typen:** `Scope`, `ScopeItem`, `TypeDeducer`, `ImplicitTypeCastTable`, `DisjunctionTypes`.
3. **Listener der Deklarationen:** `Collect*Listener` (Klassen, Structs, Unions, Interfaces, Units, Regeln, Delegates, Enum).
4. **Listener der Rümpfe:** `Body/*` und `Lowering/*`; hier wird `match` über AST-Knoten am meisten gewonnen.
5. **Stages und Driver:** 26 Stages als Pipeline `Parsing |> MacroExpansion |> … |> SaveModule`; CLI mit `CommandLineParser` bleibt C#-NuGet.

- Voraussetzung: G12 und G13 geklärt oder bewusst umgangen; Cilica-Aufrufe über die vorhandene C#-Bibliothek `Cilica.Core`, die Dependency bleibt.
- Abnahme: der gesamte `CompilerCompatibility.Tests`-Satz (430 `.scs`-Fixtures) mit der Socordia-Variante von `scc`.

### Welle 8 – `Socordia.Build.Tasks` (123 Zeilen)

`SocordiaBuildTask` als Socordia-Klasse (MSBuild-Task muss von `Microsoft.Build.Utilities.Task` erben). Zuletzt, weil sie den Compiler aufruft und beim SDK-Bootstrap einen Henne-Ei-Fall bilden kann; deshalb ruft sie `scc` per Prozess und nicht per Referenz.

### Welle 9 – Selbstübersetzung (siehe Abschnitt 6)

### Welle 10 – Aufräumen

C#-Quellen und Projektschalter entfernen, `Directory.Build.props` bereinigen, README, `learn` und Doku auf „in Socordia geschrieben“ umstellen.

## 5. Abhängigkeitsgrafik

```
Runtime ───────────────┐
Formatting (Pilot) ────┤
CodeAnalysis ──┬─ Analyzers.Api ── Analyzers.BuiltIn ──┐
               └───────────────────────────────────────┴── SocordiaC ── Build.Tasks
```

Socordia-Assemblies können C#-Assemblies referenzieren und umgekehrt. Deshalb ist die Reihenfolge nur durch die Lücken (Abschnitt 3) bestimmt, nicht durch die Sprache der Nachbarn. Tor G11 (Property-Metadaten) gilt für alle Projekte, die ein C#-Projekt (LSP, Tests) direkt referenziert.

## 6. Selbstübersetzung (Welle 9)

| Stufe | Wird gebaut von | Quelle | Zweck |
| --- | --- | --- | --- |
| Stage 0 | .NET SDK | C#-Quellen (Seed-Tag) | Seed-Compiler |
| Stage 1 | Stage 0 | `.scs`-Quellen | erster Socordia-Compiler in Socordia |
| Stage 2 | Stage 1 | `.scs`-Quellen | Compiler baut sich selbst |
| Stage 3 | Stage 2 | `.scs`-Quellen | Fixpunkt-Test |

- Abnahme: Stage 2 und Stage 3 liefern dieselbe Ausgabe. Solange G12 offen ist, wird **normalisiert** verglichen (Metadaten-Tabellen und IL je Methode, ohne MVID und Zeitstempel); Byte-Gleichheit folgt, sobald Phase 22 entblockt ist.
- Zusätzlich muss Stage 2 alle 430 Fixtures mit denselben Ergebnissen wie Stage 0 übersetzen.
- CI (`.github/workflows/tests.yml`): neuer Job `bootstrap`, der Stage 0 → 3 baut und vergleicht. Der Seed-Compiler wird als gepinntes NuGet-Tool bezogen.
- Rollback: Bleibt Stage 3 ungleich Stage 2, gilt der letzte grüne Seed; die C#-Quellen werden erst in Welle 10 gelöscht.

## 7. Risiken

| Risiko | Folge | Gegenmaßnahme |
| --- | --- | --- |
| Cilica-Grenzen (Property-Metadaten, Determinismus, Signierung, Zero-Extension) | Kein byte-gleicher Fixpunkt, C#-Konsumenten sehen keine Properties | Frühe Cilica-Erweiterung (Welle 1), normalisierter Vergleich, Property-Zugriff in öffentlichen APIs vorerst als Methoden |
| `match` kommt später als geplant | Unions ohne Vollständigkeitsprüfung, `if`-Ketten | Union-Typen trotzdem schon anlegen, Verbraucher nach `match` mechanisch umstellen |
| Fehler im Compiler fallen erst beim Portieren auf | Wellen stocken | Jede Lücke bekommt zuerst ein Fixture, dann einen Fix; Welle 0 zeigt die meisten früh |
| Großer Mehraufwand bei LINQ-Stellen | Port wird langsam | G6 vor Welle 4; bis dahin `for`-Schleifen und Pipeline |
| Differenztests werden teuer | Lange CI | Fixtures nach Gruppen aufteilen, nur betroffene Gruppen pro Welle |
| LSP bricht mit der Socordia-Assembly | Editor-Ausfall | LSP-Tests (`LSP.Tests`) als Pflichtteil der Abnahme von Welle 4 |

## 8. Offene Fragen

- Erweiterungsmethoden in Socordia: entschieden, sie laufen über den `implement`-Block für fremde Typen (Proposal `extension-methods`, G6).
- Soll `for x in expr` auch `IAsyncEnumerable<T>` (Proposal `async-sequences`) abdecken oder nur synchron?
- Sollen Token- und AST-Knoten-Typen als Union oder als Klassenhierarchie modelliert werden? Vorschlag: Token als Union, AST als Klassen (wegen `MrKWatkins.Ast`).
- Bleiben `CommandLineParser`, `Flo`, `Cilica.Core` und `MrKWatkins.Ast` dauerhaft C#-Abhängigkeiten, oder werden sie später ersetzt?
- Wo liegen die `.scs`-Quellen: neben den C#-Dateien (`src/<Projekt>/`) oder in einem Zweig `bootstrap/`? Vorschlag: neben den C#-Dateien, ein Schalter pro Projekt.
