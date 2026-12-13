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

### Phase 3 – Distil durch Cilica ersetzen (nach Phase 1 und 2)

- [x] Abhängigkeit identifiziert (DistIL.Core, direkt und transitiv über LanguageSdk.Templates.Core)
- [x] `Cilica.Core` 0.20.8-preview eingebunden (fest gepinnt). `Cilica.OptimizerTask` nicht genutzt.

- [x] Skill `cilica-optimizer` angewendet

### Phase 4 – Offene Issues (Socordia-Org/Socordia)

- [x] **Socordia-DU in .NET-11-Union-Form ausgegeben** (`sealed` Struct mit `UnionAttribute`, ein verschachteltes Struct pro Fall mit Feldern). Geprüft durch `CompilerCompatibility.Tests`. Siehe ADR 0001.

### Phase 5 – Compiler-Kompatibilitätstests (in Arbeit)

- [x] Testprojekt src/CompilerCompatibility.Tests (net10.0). Startet SocordiaC als Prozess und prüft die erzeugte Assembly.
- [x] Defekt behoben: Die Ausgabe war nicht ladbar. Ursachen: (1) Main war sync void und kehrte vor dem Schreiben zurück, (2) die Assembly hatte einen leeren Namen, (3) DefineDefaults() fehlte, sodass die Optimierungsstufe O0 nicht existierte.
- [x] hello.scs wird kompiliert, lädt und main läuft (beide Tests grün).
- [x] Assembly-Version: Platzhalter 1.0.65535.65535 behoben. Ursache: Version.Parse setzt Build/Revision auf -1, beim Schreiben wird das zu 65535. Jetzt auf vier Komponenten normalisiert (1.0.0.0).

- [x] Testgruppe DU-Form: Struct, UnionAttribute, Feld pro Fall (DiscriminatedUnionTests).
- [x] Jede Kompilation erhält einen eigenen Root-Namespace, damit mehrere Assemblies in einem Prozess laden.

### Bekannte Fehler (Compiler)

- [x] **Globale Variable wird nicht initialisiert (behoben):** Initialisierte Felder bekommen ihren Wert jetzt über einen statischen Konstruktor (`.cctor`) pro `Globals`-Typ. Vorher wurde nur ein Metadaten-Standardwert gesetzt.
- [x] **Enum-Werte beginnen bei 1 (behoben):** Nicht angegebene Werte werden ab 0 vergeben. Ursache: der Index zählte alle Kinder des Enums, nicht nur die Member.

## Phase 1 – „Distil“ identifiziert (aus ROADMAP.md, abgeschlossen)

- [x] Sicherheitswarnungen NU1903 für Microsoft.Build.Tasks.Core und Microsoft.Build.Utilities.Core behoben. Eingebunden ist 18.13.1, dotnet list package --vulnerable meldet für Socordia.Sdk keine verwundbaren Pakete mehr.
- Ziel-Frameworks: src/Directory.Build.props und TestProject1 setzen 
et11.0.

### 2.1 Hartkodierte Zielframeworks (aus ROADMAP.md, abgeschlossen)

| Datei | Aktuell | Ziel |
|---|---|---|
| `src/*/*.csproj` (13 Projekte) | net9.0 | net11.0 |
| `VSCode-Extension/LSP/LSP-Server.csproj` | net9.0 | net11.0 |
| `.vscode/launch.json`, `Backlang-Compiler/Properties/launchSettings.json` | Pfade/Args mit `net7.0` | net11.0 |
| `VSCode-Extension/Source/client/src/assets.ts:115` | `"net7.0"` | net11.0 |

### 2.2 NuGet-Pakete (aus ROADMAP.md, teilweise)

- **Eigene Backlang-Pakete:** `Backlang.Codeanalysis/Contracts/Driver 1.0.84` (VSCode-LSP), `Backlang.Templates 1.0.9` (NET.Sdk). Prüfen, ob es neuere Versionen aus dem Socordia-Repo gibt.

### Issues (aus ROADMAP.md, per Compiler-Test bestätigt)

- [x] #216 working string interpolation implementation
- [x] #193 If-Statement is implemented
- [x] #194 While-statement is implemented
