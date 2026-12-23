# Socordia – Roadmap

Stand: 2026-12-20 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (5 offen), den Projektdateien der geklonten Repos und der SDK-Analyse.

Die übrigen Repos der Organisation (VSCode-Extension, learn, learn-solution, socordia-templates, socordia-org.github.io, Proposals) haben **keine offenen Issues**. Die Upgrades dieser Repos (Zielframework, NuGet-Pakete) sind abgeschlossen und in [implemented.md](./implemented.md) dokumentiert.

---

## Phase 4 – Offene Issues (Socordia-Org/Socordia)

Sortiert nach Bereich. Die Issues mit „is implemented“ im Titel sind teilweise Tracking-Issues, die nach Prüfung geschlossen werden können.

### 4.1 Sprachfeatures (Compiler)

- [ ] #218 working unit of measure types
  - Parse-Symbol pro Einheit erzeugen, die Einheiten über den vorhandenen Modul-Initializer registrieren und `Measurement::Parse` ergänzen.
  - Den früher beobachteten Backend-Fehler bei `11<kg>` (`Argument 0 must match the parameter type`) gezielt nachprüfen.
- [ ] #217 add metrices
- [ ] #237 sample dsl macro (Feature)
  - Ein Beispiel für eine eigene DSL über `#makro`-Blöcke. Hängt am Tutorial zu XML-Bäumen (siehe Makro-Abschnitt der Roadmap).
- [ ] #240 add ExpandoObject support (Feature)
  - Dynamische Objekte über `System.Dynamic.ExpandoObject`. Die Sprache hat keine dynamische Bindung; zu klären ist, ob Felder zur Laufzeit gelesen und geschrieben werden sollen.

### 4.2 Sprachkonstrukte (offen)

Die abgehakten Punkte stehen in [implemented.md](./implemented.md#phase-4--umgesetzte-sprachkonstrukte-aus-roadmapmd).

- Mustervergleich (`match`) über Socordia-DUs mit [Vollständigkeitsprüfung](#vollständige-match-exhaustiveness)
  (offener Teil aus #198, Issue geschlossen).
- Abgleich mit C#-Union-Metadaten (Attribute, Signaturen) als Testgruppe (offener Teil aus #198)
- Hinweis: Die C#-`case`-Syntax ist im .NET-11-SDK noch nicht verfügbar. Socordia behält seine eigene Syntax (`type X = | Name(feld: typ)`).

### 4.3 Infrastruktur und Tooling

- [ ] #215 Compiler debugging options

## Hinweise

- Abgehakte Punkte stehen in [implemented.md](./implemented.md); diese Datei führt nur noch die offenen.
- Die Issue-Zusammenfassung stammt von den Titeln. Die Beschreibungen wurden nicht einzeln gelesen.

## Phase 6 – Unit-of-Measure-Konvertierungsregeln (offen)

Bezug: #218. Die vorhandenen Konvertierungsregeln sind in
[implemented.md](./implemented.md#unit-of-measure-konvertierungsregeln-phase-6) dokumentiert.

- **Mehrdeutige Pfade sind noch kein Fehler.** Bei gleich langen Wegen gewinnt der erste; ADR 0003 (Folge 6) verlangt
  einen Fehler. Es gibt dafür keinen Test.
- **Casts zwischen Unit und Nicht-Unit** sind nicht möglich: `1 as unit m` meldet „Cannot cast 'Int32' to 'M'“.
- **Division zweier Units** (`a / b`): Ergebnis als `_Per_`-Typ bilden, passend zur vorhandenen Schreibweise `unit km/h`.
- **Genauigkeit:** `double` oder `decimal` ist nicht entschieden; `decimal` steht seit #220 als primitiver Typ bereit.

Vorgaben für die offenen Fälle: [ADR 0003](./adr/0003-unit-conversion-rules.md).

## Phase 10 – Pattern Matching (umgesetzt)

Sprachstufe: 2 (neue Muster-Syntax; Vollständigkeitsprüfung für `match`).

Muster-Matching wie in C#, sowohl für Werte im Code als auch in Macros. In Makros wird direkt auf AST-Knoten gematcht, ohne dass die Knotenstruktur von Hand geprüft wird.

Umgesetzt:
- `match` mit Mustern (Konstante, Typ, Eigenschaft, Tupel, Bereich, `empty`), einmal als Anweisung und einmal als Ausdruck wie die beiden C#-`switch`-Formen. Der Compiler prüft die Vollständigkeit (Exhaustiveness) für beide Formen.
- is-Muster in Bedingungen, inklusive Bindung einer Variable (if (x is Call c)).
- Muster auf AST-Knoten in Macros mit `match_node(node) { Pattern => ... }`. Die Muster verwenden die Typen von `AstNode` und deren Eigenschaften; gebundene Knoten werden im Template über `$name` eingesetzt.
- Werkzeuge: Syntax-Highlighting für `is`, `and`, `or` und `=>`, Formatierung der Muster, semantische Tokens und Hover für Musterbindungen sowie Vervollständigung von Enum-Mitgliedern in Mustern.

### Vollständige `match` (Exhaustiveness)

Ein `match` muss vollständig sein, ob als Ausdruck oder als Anweisung. Ein Wert, den kein Fall
abdeckt, ist ein **Compilerfehler am `match`**, keine Warnung. Die Diagnose nennt die fehlenden
Varianten oder Werte.

Über einer getaggten Union muss jede Variante abgedeckt sein. Das gilt für benannte Varianten
(`type Shape = | Circle(radius: f64) | Square(side: f64)`) und für typbasierte Varianten
(`union Shape(Circle, Square);`). Die Prüfung verwendet die Varianten der aufgelösten Union, auch
aus einer referenzierten Assembly. Überlappende Nutzlasttypen machen zwei gespeicherte Varianten
nicht zu einer. Memory-Unions ohne Variantentag sind davon ausgenommen.

- Eine Variante zählt nur als vollständig abgedeckt, wenn die Muster zusammen alle ihre Werte
  erfassen. Ein Fall mit `when` oder einem einschränkenden Nutzlastmuster wie `Circle(0)` genügt
  allein nicht. Ein ungefilterter Auffangfall (`default` bzw. `_`, je nach `match`-Form) deckt
  alle übrigen Werte bewusst ab.
- Bei anderen Typen müssen alle bekannten Werte abgedeckt sein, etwa `true` und `false` bei `bool`
  oder alle Mitglieder eines Enums; lässt sich die Wertemenge nicht aufzählen, ist ein
  ungefilterter Auffangfall nötig.
- Im LSP die fehlenden Fälle vorschlagen; ein Code-Fix soll einzelne Fälle ergänzen, nicht still
  einen Auffangfall einsetzen.
- Abnahme: vollständiger und unvollständiger `match` (auch über Nicht-Unions-Typen), gefilterter
  oder eingeschränkter Fall, expliziter Auffangfall und Union aus einer referenzierten Assembly.
  Einen `match` ohne Auffangfall nach dem Hinzufügen einer neuen Variante erneut kompilieren: Er
  muss die neue Variante als fehlend melden.

## Phase 11 – Macros (geplant)

Sprachstufe: 2 für die bestehenden Makros. Block-Makros in Ausdrucksposition sind experimentell, da ihre Syntax offen ist.

Die vorhandenen Makros sind in [implemented.md](./implemented.md#standardmakros-und-zerlegung-phase-11) dokumentiert.
`match_node(node) { Pattern => ... }` ist umgesetzt und in [Phase 10](#phase-10--pattern-matching-umgesetzt) beschrieben.

- `#guard`: Entscheiden, ob zusätzlich zur bestehenden Form (Block bei wahrer Bedingung) eine explizite `else`-Form angeboten wird.
- `#swap`: Über die bestehende `i32`-Form hinaus allgemeine zuweisbare Ausdrücke unterstützen; insbesondere `arr[i()]` nur einmal auswerten.
- `#todo("msg")`: Eine Compilerdiagnose erzeugen; die aktuelle Form expandiert nur zur Nachricht als Ausdruck.
- `#dbg(expr)`: Quelltext und Wert ausgeben und den einmal ausgewerteten Wert zurückgeben; die aktuelle Form gibt nur einen `i32`-Wert zurück.

### `#first_some` als Standardmakro (geplant)

```sc
let user = #first_some(cache.find(id), database.find(id));
```

Das Makro nimmt mindestens einen Ausdruck. Alle Ausdrücke müssen denselben `Option<T>`-Typ liefern.
Es wertet sie von links nach rechts aus, jeden erreichten Ausdruck genau einmal. Bei der ersten
vorhandenen Option gibt es diese unverändert zurück; danach wird nichts mehr ausgewertet. Fehlt
überall ein Wert, bleibt das Ergebnis eine leere `Option<T>`. Der Variantentag entscheidet, nicht
der Nutzlastwert: `Some(0)` und `Some(false)` sind Treffer. Das Makro packt nichts aus, fängt keine
Exceptions ab und verlangt keine manuell geschriebenen Lambdas am Aufrufort.

In den standardmäßig importierten Makros von `Socordia.Base` anbieten. Abhängigkeit ist der
`Option<T>`-Vertrag aus Phase 29. Abnahme: Cache-Treffer ohne Datenbankaufruf, Cache-Miss mit
genau einem Fallback-Aufruf, ausschließlich leere Optionen sowie Diagnosen für leere Argumentlisten
und nicht passende Argumenttypen.

### Domänenspezifische Block-Makros (Entwurf)

DSLs sollen aus normalen Bibliotheksfunktionen und der vorhandenen `#makro`-Syntax bestehen. Die Bibliothek
entscheidet, wann und wie oft ein Block ausgeführt wird; ein Makro kürzt nur Schreibarbeit ab. Für einfache
Fälle reicht eine Funktion mit Lambda. Ein Block-Makro lohnt sich, wenn es den Aufruf lesbarer macht:

```sc
let page = #retry(3, 200<ms>) {
    let response = fetch(url);
    return response.Body;
};
```

Der geplante Makroaufruf im Ausdruck expandiert zu einem normalen Bibliotheksaufruf:

```sc
let page = retry(3, 200<ms>, () => {
    let response = fetch(url);
    return response.Body;
});
```

- Das Makro setzt den Block hygienisch als Lambda-Rumpf ein. `return` behält seine normale Funktion:
  Es verlässt das erzeugte Lambda, nicht die äußere Funktion. Argumente wie die Versuchszahl werden
  einmal ausgewertet; der Lambda-Rumpf läuft erst, wenn die Bibliothek ihn aufruft. Es gibt weder eine
  automatische Fehlerweitergabe noch eine neue Bindungsform. Für `Result` zunächst normale Kombinatoren
  wie `Bind` und `Map` verwenden.
- Wenn eine DSL später mehr Bausteine braucht, zuerst benannte Argumente, normale Aufrufe und weitere
  `#makros` verwenden. Keine neuen globalen Schlüsselwörter, keine umgedeuteten `let`-/`return`-Anweisungen
  und kein DSL-spezifischer Parser im Compiler. Bibliotheken exportieren Makros über den vorhandenen Mechanismus.
- **Editor:** Vorhandene Makro-Hervorhebung und Completion nach `#` wiederverwenden, auch für importierte
  Makros. Signaturhilfe zeigt Argumente und den erwarteten Block. Innerhalb des Blocks gilt normale
  Completion; Diagnosen aus der Expansion zeigen auf den Makroaufruf oder die betroffene Quellstelle.
- **Abnahme:** Einen Retry als Bibliotheksfunktion und dünnen Makro-Wrapper prototypisch vergleichen.
  Prüfen, dass der Block nicht vorab ausgeführt wird, bei Wiederholung lokale Bindungen frisch sind und
  der Wrapper denselben Typ und dasselbe Verhalten wie der ausgeschriebene Aufruf hat. Nur die dafür
  fehlende Unterstützung für Block-Makros in Ausdrucksposition und Lambda-Blöcke ergänzen.

#### Learn-Tutorial: XML-Bäume mit `#xml` bauen (geplant)

Im Learn-Kapitel zu Makros ein vollständiges Beispiel für eine eigene DSL zeigen. `#xml` ist ein im
Tutorial definiertes Makro, kein eingebautes Sprachkonstrukt. Das Tutorial benötigt die später
mitgelieferte Version nicht; diese verwendet dieselbe Syntax und denselben XML-Vertrag.

```sc
func main() {
    let xmlDoc = #xml {
        settings {
            general {
                autoUpdate = true;
                titlePrefix = "Sample - ";
            }
        }
    };
}
```

Das Ergebnis ist ein `System.Xml.XmlDocument` mit `settings` als Wurzelelement:

```xml
<settings>
  <general>
    <autoUpdate>true</autoUpdate>
    <titlePrefix>Sample - </titlePrefix>
  </general>
</settings>
```

Das Tutorial zeigt die vollständige Makrodefinition und drei Schritte:

1. **Blockmuster erkennen.** `name { ... }` öffnet ein Element mit Kindern; `name = ausdruck;`
   erzeugt ein Element mit Textinhalt, kein XML-Attribut und keine Variablenzuweisung. Genau ein
   Wurzelelement verlangen, Kindreihenfolge und wiederholte Namen erhalten. Der reguläre Socordia-Parser
   behandelt Blockargumente heute als Anweisungsblöcke. Für dieses Beispiel die vorhandene `#makro`-Form
   um eine wiederverwendbare Block-Eingabe erweitern, deren verschachtelte Token-Gruppen das Makro
   selbst per Muster auswertet. Keine Sonderregel für `xml` im Compiler und keine globalen DSL-Keywords.
2. **Zum DOM-Aufbau expandieren.** Zeigen, wie die Muster normalen Socordia-Code mit `XmlDocument`,
   `CreateElement` und `AppendChild` erzeugen. Text über `InnerText` setzen, nicht als XML-Markup
   zusammenbauen; Boolesche Werte als `true`/`false` schreiben. Ausdrücke zur Laufzeit einmal in
   Quellreihenfolge auswerten. Zunächst nur Elemente und Text unterstützen, keine Namespaces,
   XML-Attribute oder gemischten Inhalte.
3. **Testen und im Editor erkunden.** Ein ausführbares Fixture prüft den Ergebnistyp und den Baum,
   einschließlich Escape-Zeichen und des Leerzeichens in `titlePrefix`. Ungültige Blockformen oder
   mehrere Wurzeln am betroffenen Eintrag melden. Der Editor erkennt `#xml` wie andere Makros;
   rechts von `=` gilt normale Ausdrucks-Completion. Ohne vorgegebenes XML-Schema keine festen
   Elementnamen vorschlagen.

#### `#xml` und `#json` in `Socordia.Base` (geplant)

Beide Makros in einem opt-in-Modul `Socordia.Base.Macros.Dsl` anbieten. Das Modul wird nicht
automatisch importiert; Auflösung und LSP-Completion müssen den expliziten Import auch bei
Makros aus referenzierten Assemblies berücksichtigen. Beide nutzen dieselbe allgemeine
Block-Eingabe wie im Learn-Tutorial, aber jeweils ihre eigenen Muster für den Baumaufbau.
Keine XML-/JSON-Sonderfälle im Compiler oder eigene Sprachschlüsselwörter einführen.

- **`#xml { ... }`** liefert nach dem Tutorial-Vertrag ein `System.Xml.XmlDocument` mit genau einem
  Wurzelelement. Verschachtelte Blöcke erzeugen Kindelemente; `name = ausdruck;` setzt Textinhalt
  über `InnerText` und erzeugt keine XML-Attribute.
- **`#json { ... }`** liefert ein `System.Text.Json.Nodes.JsonObject`. `name { ... }` erzeugt ein
  verschachteltes Objekt; `name = ausdruck;` fügt einen JSON-Wert ein. Zunächst Strings, Zahlen,
  boolesche Werte, `none` als JSON-`null` und eindimensionale Arrays unterstützter Werte akzeptieren.
  Doppelte Schlüssel im selben Objekt am zweiten Eintrag melden. Kein implizites Parsen von Strings
  als JSON, kein automatisches Serialisieren beliebiger CLR-Objekte.

```sc
import Socordia.Base.Macros.Dsl;

let config = #json {
    general {
        autoUpdate = true;
        titlePrefix = "Sample - ";
        ports = [80, 443];
    }
};
```

Werte beider DSLs einmal in Quellreihenfolge auswerten. Zuerst das XML-Tutorial umsetzen, dann mit
`#json` die gemeinsame Makro-Infrastruktur verifizieren und erst danach beide über die Basisbibliothek
ausliefern. Abnahme: richtige .NET-Ergebnistypen, XML-Escaping, typisierte JSON-Werte und Arrays,
Diagnosen an ungültigen Einträgen sowie Auflösung und Completion mit und ohne expliziten Import.

#### `#grammar` für kleine Parser (geplant)

Als opt-in-Makro im selben Modul `Socordia.Base.Macros.Dsl` anbieten und als fortgeschrittenes
Learn-Beispiel dokumentieren. Der Block beschreibt einen Parser, der später zur Laufzeit Text
liest. Er verwendet dieselbe Block-Eingabe wie `#xml` und `#json`; im Compiler gibt es weder
Sonderregeln für `#grammar` noch neue Sprachschlüsselwörter.

```sc
import Socordia.Base.Macros.Dsl;

let sum_parser = #grammar {
    start(sum);
    number = digits();
    sum = separated(number, "+");
};

let parsed = sum_parser.Parse("12+34+5");
```

Das Beispiel liefert beim erfolgreichen Parsen die drei Ziffernfolgen `12`, `34` und `5`, noch
keine berechnete Summe. `start(name);` benennt genau eine Startregel. Regeln haben die Form
`name = parser;`, dürfen einander auch vorwärts referenzieren und werden nicht als gewöhnliche
Variablenzuweisungen ausgewertet.

- **Umfang:** Literale, `digits`, Sequenzen, geordnete Alternativen, optionale Teile und
  Wiederholungen (einschließlich `separated`) als normale Parser-Kombinatoren. Eine Alternative
  nimmt den ersten erfolgreichen Zweig; nach einem späteren Fehler wird diese Wahl nicht
  nachträglich geändert. `Parse` verlangt vollständigen Eingabeverbrauch. Kein implizites
  Überspringen von Leerraum.
- **Expansion:** Das Makro prüft den Regelgraphen und expandiert zu Aufrufen einer typisierten
  Parser-Bibliothek, die auch ohne Makro nutzbar ist. Der Parser-Typ folgt aus der Startregel;
  die Beispielgrammatik liefert eine Folge von Strings. Parsefehler melden an der am weitesten
  erreichten Eingabeposition, was erwartet wurde. Keine Ausführung der Grammatik beim Kompilieren.
- **Diagnosen:** Fehlende Startregel, doppelte oder unbekannte Regeln und direkte oder indirekte
  Linksrekursion als Compilerfehler am betroffenen DSL-Eintrag melden. Wiederholungen ablehnen,
  wenn ihr wiederholter Schritt ohne Zeichenverbrauch erfolgreich sein kann. Ungültiger
  Eingabetext ist dagegen ein Laufzeit-Parsefehler, kein Fehler der Makroexpansion.
- **Abnahme:** Vorwärtsreferenzen, rekursive Regeln nach Zeichenverbrauch, Alternativen,
  unvollständige Eingaben und die Fehlerfälle am Regelgraphen prüfen. Nach dem Import bietet das
  LSP Kombinatoren und sichtbare Regeln im Block an. Das Learn-Beispiel zeigt auch die Expansion
  zur gewöhnlichen Parser-API.

## Phase 12 – Sprachfeatures für vollständige .NET-Nutzung (geplant)

Ziel: Die Sprache soll die Fähigkeiten von .NET vollständig abdecken. Erweiterungsmethoden laufen über `implement` und sind daher nicht enthalten.

- Properties: `init`-Accessoren mit Schreibzugriff nur während der Initialisierung. Für die Metadaten bestehender
  `get`-/`set`-Properties siehe [bekannte Fehler](#bekannte-fehler-compiler).
- Bitfield: Codegen und Laufzeitverhalten für die bereits geparste Deklaration.
- Lambdas und Closures (`x => x + 1`, `Func<T>`, `Action`).
- Nullable Referenztypen (`T?`) und **`notnull`-Durchsetzung**: `notnull` wird derzeit nur als
  `NullableAttribute`-Metadatum emittiert; Typargumente und Zuweisungen werden noch nicht gegen Nullbarkeit geprüft.
  Geplant sind nullable Typangaben mit Flussanalyse, Null-Operatoren (`!.`, `??`, `??=`) und die Ablehnung
  von Nullable-Referenztypen als Typargument für `notnull`-Constraints. Siehe auch Phase 12.12.
- Iteratoren (`yield return`, `yield break`).
- Records und `with`-Ausdrücke; die bereits unterstützten Primärkonstruktoren dafür wiederverwenden.
- `using`-Deklaration ohne Block für `IDisposable`.
- Index vom Ende (`^1`) und Bereichszugriff auf Sequenzen; bestehende Range-Werte und `for`-Ranges unverändert lassen.
- Generische Unions (`union Option<T>(...)`). Enums sind bewusst nicht generisch.
- Default-Methoden in Interfaces.
- Attributeen: Unterstützung für nichtliterale konstante Argumente erweitern (beispielsweise Enum-Werte).
- Benannte Tuple-Elemente (`(x: 1, y: 2)`).

### 12.1 – `Span<T>` und `ReadOnlySpan<T>` (geplant)

Sprachstufe: 2 (Byref-like-Typen brauchen Lebensdauerprüfung im Compiler).

Die echten .NET-Typen `System.Span<T>` und `System.ReadOnlySpan<T>` verwenden, keine eigenen Laufzeittypen.
Die Regeln gelten für alle importierten Byref-like-Typen, erkannt an den CLR-Metadaten (`IsByRefLikeAttribute`),
nicht am Namen des Typs. Das erfasst auch Typen aus referenzierten Bibliotheken und Typaliase.

**Erste Ausbaustufe:** Lokale Variablen, synchrone Parameter und nachweisbar sichere Rückgaben; Konstruktion
aus einem Array, `Length`, `Slice` und Indexzugriff. `Span<T>` unterstützt Index-Lesen und -Schreiben,
`ReadOnlySpan<T>` nur Lesen. Der Indexer gibt in .NET eine verwaltete Referenz zurück: `span[i]` liest den Wert
an dieser Stelle, `span[i] = value` schreibt an dieselbe Stelle. Die Referenz selbst ist hier kein eigenständiger
Wert im Quelltext. Grenzprüfungen bleiben bei den .NET-Indexern und `Slice`. Implizite Konvertierung von
`Span<T>` zu `ReadOnlySpan<T>` unterstützen; nicht umgekehrt und ohne Kopie der Elemente.

```sc
import System;

func set_first(values: Span<i32>, value: i32)
{
    values[0] = value;
}

func tail(values: ReadOnlySpan<i32>) -> ReadOnlySpan<i32>
{
    return values.Slice(1);
}
```

**Lebensdauer:** Beim Binden Herkunft und erlaubten Gültigkeitsbereich erfassen und durch Zuweisungen, Aufrufe,
`Slice` und Konvertierungen weitergeben. Ein aus einem Array erzeugter Span darf zurückgegeben werden; eine
Sicht auf einen by-value übergebenen oder lokalen Struct-Speicher dagegen nicht. Eine Rückgabe wie `tail` darf
die Lebensdauer des übergebenen Spans nicht verlängern. Treffen mehrere mögliche Herkünfte zusammen, gilt die
kürzeste erlaubte Lebensdauer. Bei importierten Rückgaben die verfügbaren Ref-Safety-Metadaten berücksichtigen;
ohne ausreichenden Nachweis keinen Escape erlauben.

| Compilerfehler | Wann er gemeldet wird |
| --- | --- |
| Unzulässiger Speicherort für Byref-like-Typ | Statisches oder globales Feld, Instanzfeld einer Klasse oder eines normalen Structs, Array-Element oder Auto-Property mit solchem Backing Field. Für längerlebige Sichten auf `Memory<T>` bzw. `ReadOnlyMemory<T>` hinweisen. |
| Byref-like-Wert kann nicht geboxt werden | Zuweisung, Cast oder Aufruf mit `obj` bzw. einer Interface-Referenz, wenn dafür Boxing nötig wäre. |
| Typparameter erlaubt keinen Byref-like-Typ | Zum Beispiel `List<Span<i32>>`; zunächst keine Byref-like-Typargumente, auch nicht für importierte `allows ref struct`-Parameter. |
| Sicht überlebt ihre Quelle | Rückgabe, Zuweisung an einen weiter lebenden Speicherort oder anderer Escape, den die Herkunft des Spans nicht erlaubt. Die Meldung nennt die Quelle, wenn sie bekannt ist. |
| Byref-like-Wert kann nicht in einer Closure gespeichert werden | Lambda oder lokale Funktion erfasst den Wert und müsste ihn in Closure-Speicher ablegen. |
| Byref-like-Wert über Unterbrechung hinweg verwendet | Sobald `async`/Iteratoren verfügbar sind: Der Wert wäre nach `await` oder `yield` noch lebendig und müsste gespeichert werden. Eine rein synchrone Verwendung davor soll zulässig bleiben. |
| Indexzugriff ist schreibgeschützt | Zuweisung an einen Index von `ReadOnlySpan<T>` oder Übergabe dieses Elements an einen schreibenden `out`-Parameter. |

Diagnosen als Compilerfehler mit stabilen IDs und Quellspanne am fehlerhaften Typ bzw. Ausdruck ausgeben, vor
der IR-Erzeugung statt als Backend-Fehler. Dieselben Regeln und IDs im LSP verwenden. Abnahme: Fixtures für
Schreiben ins ursprüngliche Array, einen Slice ohne Kopie und C#-Interop in beide Richtungen; Negativfälle
prüfen die Diagnose und ihren Ort (einschließlich eines importierten Byref-like-Typs, der nicht `Span` heißt).

**Danach:** Eigene `ref struct`-Deklarationen mit CLR-Byref-like-Metadaten und Byref-like-Instanzfeldern; dafür
dieselben Lebensdauerregeln auch auf enthaltene Werte anwenden. Allgemeine `ref`-Locals/-Rückgaben, `stackalloc`,
`allows ref struct` und Bereichsindex-Syntax sind keine Voraussetzung für die erste Ausbaustufe.

### 12.2 – Unveränderliche Structs und `mut`-Member (geplant)

Sprachstufe: 2 (kein `readonly`-Schlüsselwort; `mut` als ausdrückliches Opt-out).

Standardmäßig ist alles unveränderlich: Ein gewöhnlicher `struct` ist ein unveränderlicher Struct-Wert,
Instanzfelder sind schreibgeschützt und lesende Member dürfen `self` nicht verändern. Wer Mutabilität
braucht, markiert die Deklaration mit dem bereits vorhandenen `mut` (wie bei `let mut` und
`mut`-Primärkonstruktorparametern). Ein `readonly`-Schlüsselwort wird nicht eingeführt.

```sc
struct Point(x: i32, y: i32)
{
    func sum() -> i32 { return self.x + self.y; }
}

mut struct Counter
{
    let mut Count: i32;

    func current() -> i32 { return self.Count; }
    mut func increment() { self.Count = self.Count + 1; }

    prop value: i32
    {
        get { return self.Count; }
        set { self.Count = value; }
    }
}
```

- **Standard unveränderlich:** Ein `struct` ohne `mut` erlaubt Schreibzugriffe auf Instanzspeicher nur
  während der Konstruktion. Er hat keine `let mut`-Felder, keine veränderlichen Primärkonstruktorparameter,
  keine Setter und keine `mut`-Member. Ein Feld ohne `mut` ist auch in einem `mut struct` schreibgeschützt;
  `let mut` am Feld ist das Opt-out. Diese Feldregel gilt für Structs und Klassen.
- **`mut`-Opt-out:** `mut struct` erlaubt veränderlichen Instanzspeicher. `mut func` und `mut get` markieren
  einen Member mit veränderlichem Empfänger und sind nur in einem `mut struct` zulässig; Setter sind nur
  dort erlaubt. Alles innerhalb eines `mut struct` bleibt ohne `mut` unveränderlich.
- **Empfängerregeln:** In nicht mutierenden Membern darf `self` weder ersetzt noch direkt oder über
  verschachtelte Werttyp-Felder mutiert werden. Schreibzugriffe auf `self`, Aufrufe von `mut`-Membern auf
  `self` und die Übergabe des Speichers an einen `out`-Parameter werden abgelehnt. Ein `mut`-Member verlangt
  einen veränderlichen Empfänger; Aufrufe auf einer unveränderlichen Bindung, einem schreibgeschützten Feld,
  einem temporären Wert oder einem unveränderlichen Struct-Wert werden am Aufrufausdruck abgelehnt. Der
  Schutz gilt für den Struct-Speicher, nicht für Objekte hinter Referenzfeldern. Eine `let mut`-Bindung darf
  weiterhin einen neuen Struct-Wert erhalten, auch wenn der Struct-Typ selbst nicht `mut` ist.
- **Diagnosen:** `mut` an statischen Membern, Klassen-Membern, Konstruktoren oder Settern am Schlüsselwort
  melden. `let mut`, veränderliche Primärkonstruktorparameter, `mut`-Member oder Setter in einem gewöhnlichen
  `struct` an der jeweiligen Deklaration melden. Für Socordia-Code keine stillen defensiven Kopien erzeugen;
  eine beabsichtigte Mutation kann auf einer expliziten lokalen Kopie stattfinden.
- **Interop und Abnahme:** .NET-Readonly-Metadaten korrekt konsumieren und ausgeben: unveränderliche Structs
  erhalten `IsReadOnlyAttribute` und `initonly`-Felder, `mut struct`, `let mut`-Felder und `mut`-Member
  lassen die entsprechenden Readonly-Metadaten weg; importierte Structs mit Readonly-Metadaten gelten als
  unveränderliche Empfänger. C#↔Socordia-Tests und Fixtures prüfen Konstruktion, Aufrufe ohne defensive Kopie, Mutation über
  jedes `mut`-Opt-out, die Ablehnung eines `mut`-Members auf unveränderlichem Empfänger sowie die verbotenen
  Zugriffe. Completion und Hervorhebung im LSP für `mut struct`, `mut func`, `mut get`, `mut`-Felder und
  `ref struct` im jeweiligen Deklarationskontext ergänzen.

### 12.4 – LINQ-Abfrageausdrücke (geplant)

Sprachstufe: 3 (setzt typisierte Lambdas und generische Aufrufbindung aus 12.x voraus; `IQueryable` erst mit Expression Trees).

Ziel: C#-LINQ-Abfragen sollen sich in Socordia vertraut lesen. Eine Abfrage ist ein Ausdruck und beginnt
mit `from`, nicht mit `select`. Für explizite Typen gilt die Socordia-Schreibweise `from n: i32 in numbers`
statt `from int n in numbers`. Die Beispiele zeigen geplante, noch nicht verfügbare Syntax.

```sc
let names =
    from customer in customers
    where customer.Active
    let name = customer.Name
    orderby customer.Score descending, name ascending
    select name;
```

**C#-Kernumfang:** `from … in …`, `where`, `let`, `orderby` mit mehreren Schlüsseln, `select` und
weitere `from`-Klauseln für verschachtelte Quellen. Danach `join … on … equals …`, `join … into …`
(Gruppen-Join), `group … by …` und Abfragefortsetzung mit `into` nach `select` oder `group`.
`select … into result` und `group … into result` beginnen einen neuen Abfrage-Scope: Die vorherigen
Abfragevariablen sind dann nicht mehr sichtbar. Bei `join … into matches` bleiben die Variablen
der linken Seite sichtbar, der rechte Einzelwert wird durch die Gruppe ersetzt.

- Für `IEnumerable<T>` auf vorhandene .NET-LINQ-Operatoren abbilden, nicht auf eine eigene
  Query-Runtime. Sequenzabfragen sind grundsätzlich verzögert; Sortieren und Gruppieren dürfen wie
  in .NET beim Enumerieren puffern. Eine explizit typisierte Quelle entspricht einem Element-Cast
  (`Cast<T>`), nicht `OfType<T>` oder einer impliziten Zahlenkonvertierung.
- `IQueryable<T>` erst mit [Expression Trees](#125--expression-trees-geplant) und Provider-Tests freigeben. Bis dahin klar melden, dass
  Provider-Abfragen nicht unterstützt werden, statt sie stillschweigend im Client als `IEnumerable<T>`
  auszuführen. Später gilt dieselbe Grenze für Erweiterungsklauseln ohne Provider-Abbildung.
- Klauselwörter wie `select`, `orderby`, `join` und `into` nur an den jeweiligen Abfragestellen als
  Schlüsselwörter behandeln. Das vorhandene `from` in Unit-Regeln und `where` in Constraints behalten
  ihre Bedeutung. `Span<T>` ist keine Quelle des verzögerten Abfragemodells.

#### Erweiterungen über C#-Query-Syntax hinaus

**Empfehlung nach dem Kernumfang:** `skip`, `take` und `distinct by` als optionale Klauseln. Sie bleiben
in der Reihenfolge, in der sie geschrieben werden; `skip` und `take` erwarten eine `i32`-Anzahl
und übernehmen die Randfallsemantik der .NET-Operatoren. `distinct by` behält das erste Element je
gleichem Schlüssel in der Reihenfolge der Eingabe, ohne eine Ausgabereihenfolge zu versprechen.
Für reproduzierbare Seiten müssen sowohl die Auswahl bei Duplikaten als auch die anschließende
Sortierung stabil sein (bei Gleichstand mit eindeutigem letztem Schlüssel).

```sc
let page =
    from customer in customers
    where customer.Active
    distinct by customer.Id
    orderby customer.Name, customer.Id
    skip 20
    take 10
    select customer.Name;
```

**Weitere Kandidaten, separat entscheiden:**

| Syntaxvorschlag | Nutzen und Semantik |
| --- | --- |
| `left join address in addresses on customer.Id equals address.CustomerId` | Linke Datensätze ohne Treffer behalten, ohne den Umweg über Gruppen-Join und `DefaultIfEmpty`. Die rechte Abfragevariable ist dann optional; auch bei Werttypen darf kein echter Standardwert als fehlender Treffer erscheinen. Vorher den gemeinsamen Option-/Nullable-Vertrag festlegen. |
| `from item at index in items` | Den nullbasierten Index in der an dieser Stelle enumerierten Eingabesequenz binden. In `from item at index in items where …` behalten die Treffer ihre ursprünglichen Indizes. Bei einer verschachtelten Quelle beginnt die Zählung für jede äußere Zeile neu. |
| `aggregate sum(order.Total)` bzw. `aggregate count()` | Eine Abfrage mit einem Skalar statt einer Sequenz abschließen. Ausdrücke sehen die aktuellen Abfragevariablen; erst beim Erreichen dieser terminalen Klausel wird enumeriert. Zunächst `sum` und `count` mit .NET-Typen und -Randfällen, später `any`/`all` mit Kurzschluss. |

**Diagnosen und Abnahme:** Fehler an der betreffenden Klausel melden (keine passende Quelle, `where`
nicht `bool`, unvereinbare Join-Schlüssel, Variable außerhalb ihres Scopes oder fehlendes Abfrageende).
Im LSP passende Folge-Klauseln und die jeweils sichtbaren, typisierten Abfragevariablen anbieten.
Fixtures vergleichen Reihenfolge, Ergebnisse, Abfragefortsetzung und verzögerte Auswertung mit
äquivalentem .NET-LINQ. Für Erweiterungen zusätzlich Seitengrenzen, doppelte Schlüssel bzw. Fälle ohne
Join-Treffer prüfen. Der Kern setzt typisierte Lambdas/Closures und generische Aufrufbindung voraus;
async-Abfragen und eigene Query-Provider sind nicht Teil dieses ersten Umfangs.

### 12.5 – Expression Trees (geplant)

Sprachstufe: 3 (setzt Lambdas und die Überladungsauswahl voraus). Die Kurzform `Expression<T>` ist experimentell.

Ziel: Ein Parameter kann einen Ausdruck als Datenstruktur entgegennehmen, statt dessen Ergebnis zu
bekommen. Dafür die .NET-Typen aus `System.Linq.Expressions` verwenden, kein eigenes Tree-Format.

**Wie in C#:** Der erwartete Typ bestimmt, was mit einem Lambda passiert. Ein `Func<i32, bool>` erhält
einen ausführbaren Delegate; ein `Expression<Func<i32, bool>>` erhält einen Lambda-Tree. Das gilt für
Argumente, typisierte Zuweisungen und Rückgabewerte. Bereits gebaute Trees werden unverändert weitergegeben.

**Socordia-Kurzform:** `Expression<i32>` steht für `Expression<Func<i32>>`. An einem solchen Zieltyp
kann ein gewöhnlicher Ausdruck ohne `() =>` geschrieben werden: Der Compiler behandelt ihn wie den
Rumpf eines parameterlosen Lambdas. Das gilt auch bei ausgeschriebenem `Expression<Func<i32>>`. Die
Kurzform gilt zunächst für konkrete Nicht-Delegate-Typen. Ein Alias erzeugt weder einen neuen CLR-Typ
noch eine unterscheidbare Überladung.

```sc
import System;
import System.Linq.Expressions;

func describe(tree: Expression<i32>) -> string
{
    return tree.Body.ToString();
}

func example(input: i32) -> string
{
    return describe(input + 2);
}

let predicate: Expression<Func<i32, bool>> = n => n > 0;
```

`describe(input + 2)` bekommt einen Tree für die Addition, nicht die bereits berechnete Zahl. Auch
`describe(next())` führt `next()` beim Aufruf von `describe` nicht aus: Der Tree enthält den Aufruf.
Erfasste Variablen werden wie in C# über die Closure gebunden, nicht als Momentaufnahme kopiert.
Erst wenn ein Empfänger den Tree interpretiert oder `Compile()` aufruft und den Delegate ausführt,
kann die beschriebene Berechnung stattfinden.

- **Überladungen:** Für einen Ausdruck ohne Lambda hat ein bereits passender normaler Aufruf
  Vorrang (`describe(i32)` vor `describe(Expression<i32>)`). Mit `describe(() => input + 2)`
  lässt sich in diesem Fall der Tree-Aufruf ausdrücklich wählen. Bleibt ein Lambda zwischen
  Delegate- und Tree-Überladung mehrdeutig, eine typisierte Variable verlangen statt zu raten.
- **Erster Umfang:** Ausdrucks-Lambdas, Literale, Parameter, erfasste Variablen, Operatoren,
  Konvertierungen, Memberzugriffe und Aufrufe. Den Tree aus den gebundenen Typen und der tatsächlich
  gewählten Überladung erzeugen. Block-Lambdas, `await` und Byref-like-Werte zunächst am betreffenden
  Ausdruck diagnostizieren; kein Rückfall auf sofortige Auswertung.
- **Abnahme:** Einen Tree aus Socordia in einer C#-Bibliothek inspizieren und umgekehrt einen Tree
  aus C# an eine Socordia-Funktion übergeben. Fixtures prüfen Parameter- und Aufrufknoten, veränderliche
  Captures, ausbleibende Seiteneffekte beim Bau und die Überladungswahl. Für LINQ anschließend
  nachweisen, dass `IQueryable<T>` einen Tree erhält und sich nicht unbemerkt lokal auswertet.
  Im LSP Lambda-Parameter aus dem erwarteten Delegate-Typ ableiten.

### 12.6 – Nominale Werttypen mit `newtype` (geplant)

Sprachstufe: 3. Experimentell, bis die Darstellung mit unveränderlichen Structs (12.2) abgestimmt ist.

```sc
public newtype CustomerId = i64;
public newtype OrderId = i64;

let customer = CustomerId::new(42);
let raw = customer.Value;
```

`newtype` deklariert einen eigenständigen CLR-Wertetyp mit schreibgeschütztem `Value`, keinen Typalias.
Weder der Basistyp noch ein anderer `newtype` mit demselben Basistyp ist implizit zuweisbar. Konstruktion
und Auslesen sind explizit; Operatoren des Basistyps werden nicht automatisch übernommen. Anders als
ein Type Tag bezeichnet ein `newtype` einen fachlich anderen Typ, ohne eine Wertebedingung zu prüfen.
Der CLR-Standardwert bleibt zulässig; ein `newtype` garantiert beispielsweise nicht, dass eine ID von `0` verschieden ist.

Zunächst konkrete normale Werttypen als Basis unterstützen und die .NET-Darstellung mit
[unveränderliche Structs](#122--unveränderliche-structs-und-mut-member-geplant) abstimmen. Abnahme: Zwei IDs
mit gleicher Basis sind auch für einen C#-Aufrufer unterschiedliche Typen und wählen verschiedene
Überladungen; eine Verwechslung wird am Argument diagnostiziert.

### 12.7 – `@MustUse` für Rückgabewerte (geplant)

Sprachstufe: 2 (neues Attribut mit Warnung und Metadatum).

```sc
@MustUse
func normalize_name(name: string) -> string
{
    return name.Trim();
}

let normalized = normalize_name(input);
_ = normalize_name(input);
```

Ein Aufruf als eigenständige Anweisung ohne Verwendung seines Ergebnisses erzeugt eine Warnung.
Zuweisung, Weitergabe und Rückgabe gelten als Verwendung; `_ = …` verwirft das Ergebnis bewusst
und unterdrückt die Warnung, ohne die Auswertung zu überspringen. `_` bleibt ein normaler Name, wenn
er an dieser Stelle bereits gebunden ist. Die Attribute ist zunächst nur auf aufrufbaren Membern
und freien Funktionen mit Rückgabewert zulässig, nicht auf `none`.

Die Attribute als .NET-Metadatum ausgeben und auch über Assembly-Grenzen beachten. Die Warnung
erhält eine stabile ID und ist in Build und LSP gleich konfigurierbar. Abnahme: ignorierter Aufruf,
explizites Verwerfen und Verwendung als Argument; Diagnose auch beim Aufruf einer referenzierten
Socordia-Bibliothek.

### 12.9 – Pflichtmember bei der Konstruktion (geplant)

Sprachstufe: 2 (neues Modifizierer `required` mit Prüfung bei der Konstruktion).

```sc
public class Endpoint
{
    public required prop Host: string { get; init; }
}

let endpoint = Endpoint::new() { Host = "localhost" };
```

`init` legt fest, **wann** geschrieben werden darf; `required` verlangt, **dass** beim Erzeugen
geschrieben wird. Die Objektinitialisierung folgt dem Konstruktoraufruf, führt ihn nur einmal aus
und wertet die Einträge in Quellreihenfolge aus. Zunächst Klassen unterstützen: sichtbare,
schreibbare Instanzfelder und Properties mit `init` oder `set`, einschließlich geerbter
Pflichtmember. Typfehler, doppelte Einträge und jedes fehlende Pflichtmember am Erzeugungsausdruck
melden. `required` garantiert für sich weder Nicht-null noch einen von `default` verschiedenen Wert.

Anfangs müssen Aufrufer alle Pflichtmember initialisieren, außer der gewählte Konstruktor erfüllt
bereits den .NET-Vertrag `SetsRequiredMembersAttribute`. Für Socordia-Konstruktoren den Marker
erst nach einer Prüfung aller normal abschließenden Pfade emittieren; keinen Schluss aus einzelnen
Zuweisungen ziehen. Abhängigkeit: `init`, CLR-Property-Metadaten und Objektinitialisierung. Abnahme:
fehlende, geerbte und vollständig initialisierte Member sowie C#-Interop in beide Richtungen;
Completion bietet fehlende Pflichtmember zuerst an.

### 12.12 – Postfix-Unpack `?` und nullbedingter Zugriff `!.` (geplant)

Sprachstufe: 2 (neue Operatoren `?` und `!.`; setzt die Nullflussanalyse aus Phase 12 voraus).

**`wert?` ist ein eigener, überladbarer Postfix-Operator.** Er bindet enger als binäre Operatoren und
wertet seinen Operanden genau einmal aus. `maybe? + 1` bedeutet also `(maybe?) + 1`. Benutzertypen
deklarieren `operator func unpacking(wert: Typ) -> U` nach dem vorhandenen Muster für Operatoren;
die CLR-Zuordnung `op_Unpacking` bleibt bestehen. Fehlt eine passende Überladung, meldet der Compiler
den Fehler am `?`. Im Typkontext bleibt `T?` die Nullable-Schreibweise.

```sc
let user = found_user?;      // Option<User> -> User
let text = read_result?;     // Result<string> -> string
```

Für `Option<T>` und `Result<T>` liefert `?` im Erfolgsfall den enthaltenen Wert `T`. Der Operator
ist kein boolescher Präsenztest und kehrt nicht implizit aus der umgebenden Funktion zurück.
Empfehlung für leere Optionen und fehlgeschlagene Ergebnisse: explizit fehlschlagen, statt einen
Standardwert zu liefern. Der genaue Exception-Vertrag bleibt mit den Bibliothekstypen abzustimmen.
`Result<T>` hat heute ein boolesches `op_Unpacking`; der Wechsel zur Wert-Rückgabe ist eine
Vertragsänderung. Vor der Freigabe klären, wie bestehende Aufrufer migrieren und wie Präsenz
bzw. Erfolg künftig separat geprüft wird.

**`empfänger!.Member` ist der nicht überladbare nullbedingte Zugriff**, entsprechend `?.` in C#.
Er wertet den Empfänger einmal aus. Ist er `none`, werden der Memberzugriff und seine Aufrufargumente
übersprungen, und das Ergebnis ist `none`. Andernfalls läuft der Zugriff normal. Bei Werttyp-
Ergebnissen wird der Typ nullable. Eine ununterbrochene Zugriffskette wird ab dem Nulltreffer
übersprungen; jeder weitere möglicherweise nullbare Empfänger braucht seinen eigenen `!.`-Zugriff.

```sc
let name = user!.Profile!.DisplayName ?? "Unbekannt";
let length = user!.GetLabel(load_locale()).Length;
```

Im zweiten Beispiel wird `load_locale()` nur aufgerufen, wenn `user` vorhanden ist. `!.` ist
ein eigenes Token, kein Präfix-`!` vor einem Punkt. `?.` ist in Socordia kein Nulloperator.
Zunächst lesende Zugriffe und Methodenaufrufe unterstützen; nullbedingte Zuweisungen separat planen.

**Abnahme:** Fixtures für Standard-Unpack und eine eigene Überladung, fehlende Überladung, den
Unterschied zu `T?` sowie gemischte Zugriffe wie `(found_user?)!.Name`. Für `!.` mit Nebenwirkungen
nachweisen, dass der Empfänger genau einmal und die Aufrufargumente bei `none` gar nicht ausgewertet
werden. Das LSP bietet nach `!.` dieselben Member wie nach `.` am nicht-nullbaren Empfängertyp an.

## Phase 21 – Multi-Targeting (geplant)

Ziel: `TargetFrameworks` mit mehreren Zielen bauen. Die Referenz-Assemblies sind umgesetzt und in [implemented.md](./implemented.md) beschrieben.

- `Socordia.OuterBuild.targets` kennt heute nur `Publish`; Cross-Targeting-Dispatch für `Build`, `Pack` und `Test` prüfen/ergänzen.
- Tests mit `TargetFrameworks` und einer Referenz auf eine Library (Metadaten/IL-Grenze).

Abhängigkeit: Phase 20 (TFM-Metadaten) und die Referenz-Assemblies (umgesetzt).

## Phase 22 – Deterministische Builds und Assembly-Signierung (blockiert)

Ziel: Reproduzierbare Ausgaben und stark benannte Assemblies.

Blockiert durch Cilica 0.20.8-preview. Geprüft in `Cilica.xml` und per Reflection:

- `ModuleDef.Save` schreibt keine deterministische MVID und keinen deterministischen Zeitstempel; es gibt keine Option dafür.
- Signierung: `ModuleWriteOptions` kennt nur `PublicSign` (leere Strong-Name-Reservierung) und `StripSignatures`. Eine Signierung mit privatem Schlüssel (`.snk`/`.pfx`) ist nicht möglich. Der letzte String-Parameter von `Save` ist `backupPath`, kein Schlüsselpfad.
- `AssemblyOriginatorKeyFile` steht in den `CoreCompileInput`s, wird aber nicht ausgewertet.

Offene Wege:

- Cilica erweitern (Determinismus und Signierung mit Schlüssel), oder
- Nachbearbeitung der PE-Datei nach dem Compile (MVID/Zeitstempel setzen, Strong-Name-Signatur mit einem Signierwerkzeug).

Abhängigkeit: Phase 20; Entblockung durch Cilica.

## Phase 23 – Compiler-Server und inkrementelle Kompilierung (geplant)

Ziel: Wiederholungsbuilds und Editor-Analysen ohne vollständige Neukompilation.

- Compiler-Prozess/-Server mit Cache je Datei/Syntaxbaum; `SocordiaBuildTask` nutzt ihn optional.
- LSP-`DocumentParser` und Compiler-Cache teilen (heute parst der Editor getrennt, der Build kompiliert immer alle Quellen neu).
- Analyzer nur für geänderte Dokumente ausführen.
- Test/Messung: Build mit einer geänderten Datei kompiliert nicht alles neu.

Abhängigkeit: keine; nutzt Phase 17/19.

## Phase 28 – Source-Generatoren (geplant)

Ziel: Compile-Zeit-Codeerzeugung aus Attributeen, unabhängig von Makros und Mixins.

- Generator-Vertrag analog zu `IDiagnosticAnalyzer` (Assembly mit `ISourceGenerator`); Laden über Projekt-Item/NuGet.
- Ausführung in `Driver.Compile` vor `ValidationStage` (nach Mixin-Expansion und Lowering einplanen); generierte Dateien in `DebugLocations`/Diagnosen sichtbar machen.
- Erster Generator als Beispiel (z. B. `@Serializable`), Test über eine Assembly-Grenze.

Abhängigkeit: Phase 25/27 (API und Ladeinfrastruktur).

## Phase 29 – Socordia.Runtime ausbauen (geplant)

Ziel: Laufzeitbausteine für neue Sprachfeatures und die Standardbibliothek.

- `Result<T>`/`Sealed<T>` um Kombinatoren und `Option<T>` ergänzen; den Unpack-Vertrag für `Result<T>` und
  `Option<T>` nach Phase 12.12 festlegen.
- Hilfstypen für `async`/`await` (Phase 9) und String-Interpolation. Span/Slice verwendet die .NET-Typen und
  deren Grenzprüfungen (Phase 12.1), keine eigenen Laufzeittypen.
- Attribute/Templates konsolidieren, API-Doku und Tests.

Abhängigkeit: Phase 9/12 bei Bedarf; sonst unabhängig.

## Phase 30 – Socordia.Base ausbauen (geplant)

Ziel: Die Standardbibliothek über die vorhandenen Mixins hinaus erweitern.

- Offen: JSON-APIs, Datei-I/O und Assertions für Tests; weitere Mixins nach dem Muster `Socordia.Base/Mixins/*.scs`.
- Standardmakro `#first_some` und opt-in DSL-Makros `#xml`, `#json` und `#grammar` nach Phase 11 bereitstellen.
- Standardallokatoren nach Phase 12.19 bereitstellen: Arena, native Einzelallokationen und festes Speicherbudget.
- Bibliotheksgrenze mitprüfen: Makros reisen über `MacroLibAttribute`, Mixins über das Template in `Describe()` und Units über `MeasureAttribute`; Tests über eine Assembly-Grenze.

Abhängigkeit: Phase 12/29 bei Sprachbezug.

## Phase 34 – `yield return` mit generierter Zustandsmaschine

Sprachstufe: 3 (neues Schlüsselwort `yield` und Zustandsmaschine).

Ziel: Iteratoren wie in C#: Eine Funktion mit `yield return` liefert ihre Werte schrittweise und der Compiler erzeugt dafür eine Zustandsmaschine statt einer gewöhnlichen Methode.

Umgesetzt und dokumentiert in [implemented.md](./implemented.md): `yield return`/`yield break` mit Zustandsmaschine, Feature-Gating, Diagnosen, LSP-Completion, Syntax-Highlighting, Hover und Semantic Tokens, PDB-Sequenzpunkte an Suspensionspunkten, Iteratoren als Instanzmethoden sowie generische Funktionen, generische Instanzmethoden und Iteratoren in generischen deklarierenden Typen. `yield` in `try` mit `finally`/`catch` und `defer` erhält Ausnahmen und Aufräumen über Suspensionspunkte hinweg.

## Phase 38 – Blocker für die Selbstübersetzung (geplant)

Ziel: Die Lücken schließen, die beim Portieren des Compilers in Socordia auftreten. Quelle: [bootstrap-plan.md](./bootstrap-plan.md), Abschnitt 3. Die Punkte stammen aus Probeläufen mit dem gebauten `scc`. Die Reihenfolge folgt der Welle 1 des Plans.

- [ ] **`??` und `T?` (G5):** `a ?? b` und `string?` werden nicht geparst. Entscheidung mit den Proposals `none-operator` und `postfix-unpack-and-null-conditional`.
- [ ] **String-Indexer (G14):** `s[0]` meldet „Indexing requires an array or a type with an indexer“. `s.get_Chars(0)` funktioniert.
- [ ] **Klasse ohne Konstruktor (G17):** `Node::new()` ohne deklarierten Konstruktor meldet „No constructor … matches“. Structs bekommen einen Standardkonstruktor, Klassen nicht.
- [ ] **`is`-Typtest und `match` (G2):** `x is string` und `match`/`switch` im Rumpf werden nicht geparst. Umsetzung nach Phase 10.
- [ ] **Gemischte Operatoren für weitere Integer-Typen in `Socordia.Base`:** `Extensions/BigInteger.scs` deckt `i32` und `i64` ab. `u32`, `u64` und kleinere Typen fehlen; `u32` und `u64` hängen an der fehlenden Zero-Extension (siehe Bekannte Fehler). Danach die Operatoren für `u32` und `u64` ergänzen und die Datei aus einer Tabelle erzeugen statt von Hand, damit `i16`, `u8` usw. leicht dazukommen.
- [ ] **Exceptions: offene Formen:** `throw;` zum erneuten Werfen ([exceptions](../../Proposals/planned/exceptions.md)).
- [ ] **Potenz `**` für weitere Typen:** `**` auf `u32`, `u64` und kleineren Typen.
- [ ] **Modulo `%` auf eigenen Typen:** Ein eigenes `op_Modulus` auf einem Typ ist nicht geprüft.

Abhängigkeiten: Der Punkt „Property-Metadaten“ aus den bekannten Fehlern (Cilica) bleibt ein Tor für die Welle mit öffentlichen APIs. Die Abnahme jedes Punkts: ein Fixture unter `Fixtures/Features/`, das vorher fehlschlägt.

## Phase 39 – Typdeklaration im `implement`-Block (geplant)

Sprachstufe: 2 (neue Deklarationsform; `class` und `struct` sind bereits Schlüsselwörter).

Ziel: Eine Klasse oder einen Struct direkt im `implement`-Block deklarieren, damit keine leere Typdeklaration vorher geschrieben werden muss. Der Block ist dann die vollständige Typdeklaration; ein späteres `implement <Typ>` bleibt eine Erweiterung dieses Typs.

```scs
public implement class Counter
{
    let value: i32;

    func Increment()
    {
        value++;
    }
}

implement struct Point
{
    let x: i32;
    let y: i32;
}
```

Die Form mit `class`/`struct` nach `implement` ist die geplante Syntax. Eine Attribute (`@ImplementClass`/`@ImplementStruct`) wird nicht gewählt: Sie würde eine Deklarationsart über Metadaten ausdrücken und den vollständigen Klassenkopf zusätzlich im `implement`-Parser nötig machen.

- **Kopf und Inhalt:** Der Kopf entspricht der normalen Deklaration, nur mit vorangestelltem `implement`: Typparameter, Primärkonstruktor, Basisklasse/Schnittstellen, `includes`, `where`-Constraints und alle normalen Klassen-/Struct-Member einschließlich Feldern. Modifikatoren stehen wie bei anderen Deklarationen vor `implement` (`public implement class Counter`).
- **Gültigkeit:** Nur ein einzelner, lokaler, einfacher Typname mit `class` oder `struct`; keine Typ-Ranges, keine fremden oder qualifizierten Ziele. In Mixin-Rümpfen und für `implement SELF` ist die Deklaration verboten.
- **Kein Zusammenführen:** Existiert der Typ bereits (auch in einer referenzierten Assembly), ist es ein Fehler; die Form deklariert immer einen neuen Typ. Weitere normale `implement <Typ>`-Blöcke dürfen folgen und erweitern den deklarierten Typ.
- **Bestehendes Verhalten:** `implement <Typ>` ohne `class`/`struct` bleibt unverändert (lokale Member bzw. Extension Methods für fremde Typen). `Box<T>` nach `implement class` bedeutet Typparameter, in einem normalen `implement`-Block weiterhin Typargumente.
- **Umsetzung:** Der Parser leitet `implement class`/`implement struct` auf die vorhandenen Typdeklarationsparser um; der Block umfasst den vollständigen Typkörper. Sammel- und Analyzer-Stufen behandeln den Knoten wie eine normale Typdeklaration; `implement <Typ>` bleibt der Erweiterungspfad.
- **Ausgabe und Abnahme:** Der Typ wird wie eine gewöhnliche Klassen-/Struct-Deklaration emittiert und ist für C# und Reflection sichtbar. Fixture mit Klasse und Struct inline (Felder, Konstruktor, Destruktor), generischer Klasse mit Primärkonstruktor und Basisklasse/Schnittstelle; Fehler bei existierendem Typ, Typ-Range und Mixin; nachfolgender `implement`-Block erweitert den Typ; bestehende Implement-Block-Fixtures unverändert; LSP-Highlighting, Hover, Go-to-Definition und Completion nach `implement` (`class`, `struct`).

Abhängigkeit: keine neuen Laufzeittypen; baut auf den vorhandenen Klassen-/Struct-Parsern und Implement-Block-Tests auf.

## Phase 40 – Mixin-Templates ausbauen (geplant)

Ziel: Die restlichen Punkte der aufgelösten Mixin-Roadmap (Phasen 2–4) umsetzen, in der dort empfohlenen Reihenfolge. Grundlage sind die vorhandenen Member-Loops, `$init`, `$doc` und `$rule`/`$code`; die bereits umgesetzten Teile stehen in [implemented.md](./implemented.md#mixins--phase-13-aus-roadmapmd), der aktuelle Stand und die Grenzen in [mixins.md](../../learn/src/mixins.md). Offene Fragen des angenommenen Proposals stehen in [mixin-templates.md](../../Proposals/1.0/mixin-templates.md), Abschnitt Open Questions.

**Phase 2 – Codegenerierung**

- [x] **Generierte Factories:** Ein Mixin erzeugt eine Factory-Methode, die eine Instanz des Ziels aufbaut. `$init` deckt bisher nur Konstruktoren ab.
- [x] **Field-Defaults und Primary-Constructor-Synthese:** `$init` weist Feld-Defaults am Anfang des generierten Konstruktors zu und übernimmt ohne expliziten Header die Parameter eines Primärkonstruktors (siehe `mixins.md`, `$init`).
- [x] **Statische Member-Loops:** `$isStatic` ist als Loop-Wert vorhanden, meldet aber immer `false`: `MixinLogic.AddMembers` führt Felder, Properties, Methoden, Konstruktoren und Indexer fest als Instanz-Member; unveränderliche Instanzfelder landen stattdessen als statische Konstanten in `$constants`. Geplant: statische Member korrekt erfassen und Loops auf sie eingrenzen.
- [x] **Statische Methoden und Properties:** Statische Member, die ein Mixin erzeugt, werden als statisch deklariert und emittiert. `CollectImplementationsListener.CreateAccessor` erzeugt statische Property-Accessoren ohne Empfänger; statische Property-Zugriffe (`Typ::Prop` lesen und schreiben, auch verbunden und als bloßer Name) sind in `Utils.Values` und `BinaryOperatorListener` vorhanden; statische Member auf fremden Typen werden als statische Holder-Member ohne Empfänger emittiert.
- [x] **Attribute mit Parametern:** Attribute mit Argumenten werden beim Expandieren mit Mixin-Parametern und Platzhaltern gerendert und an das Ziel angehängt; führende und Body-Attribute erscheinen dabei nicht doppelt. Das Bibliothekstemplate bewahrt die Attributquelltexte mit Platzhaltern. `$attributes` stellt `$attributeText` und `$arguments` bereit, `$hasAttribute(Name, Argumente…)` prüft zusätzlich die Argumentwerte in Reihenfolge. Tests: `MixinTests.AttributeArguments_PlaceholdersAreRendered`, `AttributesWithArguments_AppearOnceWithTheirArguments`, `AttributeArguments_SurviveTheLibraryTemplate`, `Logic_Attributes_ExposeArgumentsAndSupportMatching`.

**Phase 3 – Powertools**

- [ ] **`$quote`/`$splice` und AST-Makros in Mixin-Bodies:** Generierten Code aus AST-Fragmenten statt aus Quelltext-Platzhaltern zusammensetzen. Teilweise umgesetzt: `$let name = $quote { … };` und `$splice($name)` setzen benannte Quelltext-Fragmente an beliebiger Stelle ein, auch in Member-Loops (siehe `mixins.md`, `$quote` and `$splice`). Offen bleiben die AST-Makros; die Fragmente sind Text mit Platzhaltern, keine Syntaxbäume. Bezug: [mixin-object-graph.md](../../Proposals/planned/mixin-object-graph.md) (Entwurf zum Template-Objektgraphen).
- [ ] **Hygiene jenseits von `$gensym`:** Generierte lokale Namen und Parameter kollisionsfrei machen, ohne dass der Mixin-Autor jedes `$gensym` von Hand setzt.

**Phase 4 – Tooling**

- [ ] **Test-/Template-Debugging:** Ein Mittel, um die Expansion eines Mixins nachzuvollziehen (Rule-Auswahl, Loops, Platzhalter). Ein Template-Debugger existiert noch nicht (`mixins.md`, Limits); er baut auf Rule-Auswahl, Member-Loops und Expansion auf.

Abhängigkeiten: Die statischen Loops und statischen Member (Phase 2) bauen auf den vorhandenen Member-Loops und der Template-Expansion auf; Template-Debugging (Phase 4) baut auf Rule-Auswahl, Member-Loops und Expansion auf; `$quote`/`$splice` (Phase 3) ist unabhängig und kann später priorisiert werden. Empfohlene Reihenfolge: Phase 2, dann Phase 3, dann Phase 4.

Nicht eingeplant: Mixin-Komposition/Overrides, konditionale Includes und Modifier/Sichtbarkeit (nicht ausgewählt) sowie Mixins auf Records. Records als Deklaration plant Phase 12; record-spezifisches Mixin-Verhalten ist laut `mixins.md` (Limits) nicht geplant, und der Standardmixin `Record` deckt Typen ab, die ihn einbinden.

## Bekannte Fehler (Compiler)

Behobene Fehler stehen mit ihrer Begründung in [implemented.md](./implemented.md#compiler-fehler-behoben-aus-roadmapmd).

- [ ] **Property ohne Metadaten-Eintrag:** Eine Property wird über ihre Accessoren (`get_X`, `set_X`) emittiert, aber nicht als Property-Zeile in den Metadaten: `Cilica.AsmIO.PropertyDef` hat nur einen internen Konstruktor, und `TypeDef` bietet keine Methode, eine Property anzulegen. Für Socordia-Code ist die Property vollständig nutzbar; ein C#- oder Reflection-Consumer sieht nur `get_X`/`set_X`. Behoben werden kann das erst mit einer öffentlichen API in Cilica.

- [ ] **Keine Zero-Extension unsignierter Ganzzahlen:** Der Emitter von Cilica kann `u8`, `u16` und `u32` nicht in einen breiteren Ganzzahltyp erweitern; der Versuch endet in „Operation is not valid due to the current state of the object“. `ImplicitTypeCastTable.CanEmitWidening` bietet diese Umwandlung deshalb gar nicht erst an: `let wide: i64 = small;` mit `small: u32` meldet „Type mismatch“, und `u8 + i16` meldet „they have no common type“. In die Fließkommatypen (`f32`, `f64`) funktioniert die Erweiterung. Behebbar erst mit einer Korrektur in Cilica.
- [ ] **Keine ausdrückliche Verengung:** Es gibt keinen Cast, der eine breite Zahl in eine schmale umwandelt. `as` wandelt Einheiten, Referenzen und Boxen um, aber keine Zahl in eine andere, und eine Umwandlungsfunktion wie `i32(x)` ist nicht umgesetzt; ein Wert, der nicht passt, ist deshalb ein Fehler ohne Ausweg.

- [ ] **`return` in `finally`:** Scheitert weiter an der IR-Prüfung („Block must contain a terminator“).



