# Socordia – Roadmap

Stand: 2026-12-15 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (6 offen), den Projektdateien der geklonten Repos und der SDK-Analyse.

Die übrigen Repos der Organisation (VSCode-Extension, learn, learn-solution, socordia-templates, socordia-org.github.io, Proposals) haben **keine offenen Issues**. Die Upgrades dieser Repos (Zielframework, NuGet-Pakete) sind abgeschlossen und in [implemented.md](./implemented.md) dokumentiert.

---

## Phase 4 – Offene Issues (Socordia-Org/Socordia)

Sortiert nach Bereich. Die Issues mit „is implemented“ im Titel sind teilweise Tracking-Issues, die nach Prüfung geschlossen werden können.

### 4.1 Sprachfeatures (Compiler)

- [ ] #183 Is Pattern for ranges (Feature)
- [ ] #218 working unit of measure types
  - Parse-Symbol pro Einheit erzeugen, die Einheiten über den vorhandenen Modul-Initializer registrieren und `Measurement::Parse` ergänzen.
  - Den früher beobachteten Backend-Fehler bei `11<kg>` (`Argument 0 must match the parameter type`) gezielt nachprüfen.
- [ ] #217 add metrices

### 4.2 Sprachkonstrukte (offen)

Die abgehakten Punkte stehen in [implemented.md](./implemented.md#phase-4--umgesetzte-sprachkonstrukte-aus-roadmapmd).

- Mustervergleich (`switch`) über Socordia-DUs mit [Vollständigkeitsprüfung](#vollständige-switches-über-unions)
  (offener Teil aus #198, Issue geschlossen).
- Abgleich mit C#-Union-Metadaten (Attribute, Signaturen) als Testgruppe (offener Teil aus #198)
- Hinweis: Die C#-`case`-Syntax ist im .NET-11-SDK noch nicht verfügbar. Socordia behält seine eigene Syntax (`type X = | Name(feld: typ)`).

### 4.3 Infrastruktur und Tooling

- [ ] #215 Compiler debugging options

## Hinweise

- Abgehakte Punkte stehen in [implemented.md](./implemented.md); diese Datei führt nur noch die offenen.
- Die Issue-Zusammenfassung stammt von den Titeln. Die Beschreibungen wurden nicht einzeln gelesen.

## Phase 5 – Compiler-Kompatibilitätstests (in Arbeit)

- [ ] Metadaten-Vergleich mit einer C#-Referenz (Typen, Methoden, Signaturen) als zweite Testgruppe.
- [ ] IL-Vergleich mit einem Disassembler (z. B. ICSharpCode.Decompiler) als dritte Testgruppe.
- [ ] SDK-Beispielprojekt `SdkSample` als End-to-End-Regressionstest bauen und ausführen.

## Phase 6 – Unit-of-Measure-Konvertierungsregeln (offen)

Bezug: #218. Die vorhandenen Konvertierungsregeln sind in
[implemented.md](./implemented.md#unit-of-measure-konvertierungsregeln-phase-6) dokumentiert.

- **Mehrdeutige Pfade sind noch kein Fehler.** Bei gleich langen Wegen gewinnt der erste; ADR 0003 (Folge 6) verlangt
  einen Fehler. Es gibt dafür keinen Test.
- **Casts zwischen Unit und Nicht-Unit** sind nicht möglich: `1 as unit m` meldet „Cannot cast 'Int32' to 'M'“.
- **Division zweier Units** (`a / b`): Ergebnis als `_Per_`-Typ bilden, passend zur vorhandenen Schreibweise `unit km/h`.
- **Genauigkeit:** `double` oder `decimal` ist nicht entschieden; `decimal` steht seit #220 als primitiver Typ bereit.

Vorgaben für die offenen Fälle: [ADR 0003](./adr/0003-unit-conversion-rules.md).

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

Ziel: Wertebedingungen direkt am Typ ausdrücken und zur Compile-Zeit prüfen. Die folgende Syntax ist geplant,
noch nicht verfügbar.

### Tags verwenden und kombinieren

Tag-Namen werden kleingeschrieben; mehrteilige Namen verwenden Unterstriche. Ein oder mehrere Tags stehen
mit Leerzeichen vor demselben Basistyp. Das gilt für Variablen, Felder, Parameter und Rückgabewerte:

```sc
let retries: non_negative i32 = 3;
let batch_size: positive even i32 = 8;

func default_scale() -> finite positive f32
{
    return 1.5;
}

func divide(value: i32, divisor: non_zero i32) -> i32
{
    return value / divisor;
}
```

Alle angegebenen Bedingungen müssen gelten: `positive even i32` akzeptiert `8`, aber weder `3` noch `-2`.
Die Reihenfolge ist egal (`positive even i32` und `even positive i32` sind derselbe Typ). Doppelte Tags
wie `even even i32` sind nicht erlaubt.

Ein bereits getaggter Wert kann an seinen Basistyp oder an denselben Basistyp mit weniger der vorhandenen Tags
übergeben werden (`positive even i32` → `even i32` → `i32`). Einen fehlenden Tag darf ein Wert nur dazubekommen,
wenn er zur Compile-Zeit bekannt ist und alle geforderten Bedingungen erfüllt. Deshalb ist `divide(12, 3)`
zulässig, `divide(12, 0)` dagegen ein Compilerfehler. Ein ungetaggter Laufzeitwert ist ebenfalls nicht zulässig;
es gibt keine implizite Laufzeitprüfung. Aus einem Tag werden keine weiteren Tags implizit abgeleitet.

### Eigene Tags deklarieren

Vorgeschlagene Form: `tag name(wert: Basistyp) where Bedingung;`. Die Deklaration benennt einen konkreten
Basistyp; der Wertparameter gilt nur in der booleschen Bedingung.

```sc
tag port(value: i32) where value >= 1 && value <= 65535;

let http_port: port i32 = 8080;
let even_port: port even i32 = 8080;
```

### Standard-Tags in `Socordia.Base`

| Tag | Zulässige Basistypen | Bedingung |
| --- | --- | --- |
| `non_zero` | Ganzzahlen, `decimal`, `f32`, `f64` | Nicht null, auch nicht `-0.0`; kein `NaN` |
| `positive` | Ganzzahlen, `decimal`, `f32`, `f64` | Größer als null |
| `non_negative` | Vorzeichenbehaftete Ganzzahlen, `decimal`, `f32`, `f64` | Größer oder gleich null |
| `negative` | Vorzeichenbehaftete Ganzzahlen, `decimal`, `f32`, `f64` | Kleiner als null |
| `non_positive` | Vorzeichenbehaftete Ganzzahlen, `decimal`, `f32`, `f64` | Kleiner oder gleich null |
| `even` | Ganzzahlen | Ohne Rest durch zwei teilbar |
| `odd` | Ganzzahlen | Nicht ohne Rest durch zwei teilbar |
| `finite` | `f32`, `f64` | Weder `NaN` noch positive oder negative Unendlichkeit |
| `non_empty` | `string` | Enthält mindestens ein Zeichen; Leerzeichen zählen mit |

Vorzeichenbedingungen allein schließen Unendlichkeit nicht aus. `finite positive f32` fordert beides:
einen endlichen und einen positiven Wert.

Offen bleibt die Schreibweise für Tags an Arrays: `non_zero i32[]` könnte entweder den Elementtyp oder das
Array selbst meinen. Der Entwurf legt diese Form deshalb noch nicht fest.

## Phase 10 – Pattern Matching (geplant, später)

Ziel: Muster-Matching wie in C#, sowohl für Werte im Code als auch in Macros. In Macros soll direkt auf AST-Knoten gematcht werden können, ohne dass die Knotenstruktur von Hand geprüft wird.

Geplant:
- switch-Ausdruck mit Mustern (Konstante, Typ, Eigenschaft, Tupel, Bereich).
- is-Muster in Bedingungen, inklusive Bindung einer Variable (if (x is Call c)).
- Muster auf AST-Knoten in Macros, z. B. ein Muster auf einen Aufruf mit bestimmten Argumenten.

Offen (noch nicht entschieden):
- Welche Muster-Formen zuerst umgesetzt werden.
- Ob Muster-Matching auf Knoten über die Typen von AstNode oder über eine eigene Muster-Syntax für Macros läuft.
- Wie nicht erschöpfende Matches über andere Typen als Unions behandelt werden.

### Vollständige Switches über Unions

Ein `switch` über eine getaggte Union muss jede Variante abdecken, ob als Ausdruck oder als
Anweisung. Das gilt für benannte Varianten (`type Shape = | Circle(radius: f64) | Square(side: f64)`)
und für typbasierte Varianten (`union Shape(Circle, Square);`). Die Prüfung verwendet die
Varianten der aufgelösten Union, auch aus einer referenzierten Assembly. Überlappende Nutzlasttypen
machen zwei gespeicherte Varianten nicht zu einer. Memory-Unions ohne Variantentag sind davon ausgenommen.

- Eine Variante zählt nur als vollständig abgedeckt, wenn die Muster zusammen alle ihre Werte
  erfassen. Ein Fall mit `when` oder einem einschränkenden Nutzlastmuster wie `Circle(0)` genügt
  allein nicht. Ein ungefilterter Auffangfall (`default` bzw. `_`, je nach Switch-Form) deckt
  alle übrigen Varianten bewusst ab.
- Eine fehlende Variante ist ein **Compilerfehler am `switch`**, keine Warnung. Die Diagnose nennt
  alle fehlenden oder nur teilweise abgedeckten Varianten, etwa `Square`. Im LSP die fehlenden
  Fälle vorschlagen; ein Code-Fix soll einzelne Fälle ergänzen, nicht still einen Auffangfall einsetzen.
- Abnahme: vollständiger und unvollständiger Switch, gefilterter oder eingeschränkter Fall, expliziter
  Auffangfall und Union aus einer referenzierten Assembly. Einen Switch ohne Auffangfall nach dem
  Hinzufügen einer neuen Variante erneut kompilieren: Er muss die neue Variante als fehlend melden.

## Phase 11 – Macros (geplant)

Die vorhandenen Makros sind in [implemented.md](./implemented.md#standardmakros-und-zerlegung-phase-11) dokumentiert.

- `#guard`: Entscheiden, ob zusätzlich zur bestehenden Form (Block bei wahrer Bedingung) eine explizite `else`-Form angeboten wird.
- `#swap`: Über die bestehende `i32`-Form hinaus allgemeine zuweisbare Ausdrücke unterstützen; insbesondere `arr[i()]` nur einmal auswerten.
- `#todo("msg")`: Eine Compilerdiagnose erzeugen; die aktuelle Form expandiert nur zur Nachricht als Ausdruck.
- `#dbg(expr)`: Quelltext und Wert ausgeben und den einmal ausgewerteten Wert zurückgeben; die aktuelle Form gibt nur einen `i32`-Wert zurück.
- `match_node(node) { Pattern => ... }`: Musterprüfung direkt auf AST-Knoten. Hängt von [Phase 10](#phase-10--pattern-matching-geplant-später) ab.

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
- Varianz bei Generics (`in`/`out`).
- Generische Unions (`union Option<T>(...)`). Enums sind bewusst nicht generisch.
- Default-Methoden in Interfaces.
- Annotationen: Unterstützung für nichtliterale konstante Argumente erweitern (beispielsweise Enum-Werte).
- Benannte Tuple-Elemente (`(x: 1, y: 2)`).

### 12.1 – `Span<T>` und `ReadOnlySpan<T>` (geplant)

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

### 12.2 – `readonly struct` und `readonly`-Member (geplant)

Vorgeschlagene Syntax: `readonly struct` für einen unveränderlichen Struct-Wert, `readonly func` für eine
nicht mutierende Instanzmethode eines Structs und `readonly get` für einen einzelnen Property- oder
Indexer-Getter. Ein gewöhnlicher Struct kann so lesende und schreibende Member getrennt deklarieren.

```sc
readonly struct Point(x: i32, y: i32)
{
    func sum() -> i32 { return self.x + self.y; }
}

struct Counter
{
    let Count: i32;

    readonly func current() -> i32 { return self.Count; }
    func increment() { self.Count = self.Count + 1; }

    prop value: i32
    {
        readonly get { return self.Count; }
        set { self.Count = value; }
    }
}
```

- **Readonly-Struct:** Instanzspeicher darf nur während der Konstruktion beschrieben werden. Keine
  `mut`-Primärkonstruktorparameter oder Instanz-Setter; lesende Instanzmember sind implizit `readonly`.
  Eine lokale Variable kann weiterhin einen neuen Struct-Wert bekommen, wenn ihre Bindung veränderlich ist.
- **Readonly-Member:** `self` darf weder ersetzt noch direkt oder über verschachtelte Werttyp-Felder mutiert
  werden. Schreibende Member-Aufrufe auf `self` und die Übergabe seines Speichers an einen `out`-Parameter
  werden abgelehnt. Der Schutz gilt für den Struct-Speicher, nicht für Objekte hinter Referenzfeldern.
- **Diagnosen:** Ungültigen Modifizierer an statischen Membern, Klassen-Membern, Konstruktoren oder Settern
  am Schlüsselwort melden; Schreibzugriffe und Aufrufe nicht-readonly Member auf einem readonly Empfänger
  am jeweiligen Ausdruck melden. Für Socordia-Code keine stillen defensiven Kopien erzeugen; eine beabsichtigte
  Mutation kann auf einer expliziten lokalen Kopie stattfinden.
- **Interop und Abnahme:** .NET-Readonly-Metadaten für Struct, Member und Instanzfelder korrekt konsumieren
  und ausgeben (`IsReadOnlyAttribute`, `initonly` für Felder). C#↔Socordia-Tests und Fixtures prüfen Konstruktion,
  Aufruf ohne defensive Kopie, einen Getter neben einem normalen Setter sowie die verbotenen Zugriffe.
  Completion und Hervorhebung im LSP für `readonly struct`, `readonly func`, `readonly get` und `ref struct`
  im jeweiligen Deklarationskontext ergänzen.

### 12.3 – `catch` mit `when`-Filter (geplant)

Die vorhandene Form `catch (name: Typ)` um `when (<boolescher Ausdruck>)` vor dem Rumpf erweitern.
Gefilterte und ungefilterte Handler dürfen gemischt werden.

```sc
import System;

func report(error: Exception)
{
    try
    {
        throw error;
    }
    catch (e: Exception) when (e.Message == "retry")
    {
        print("Retry requested");
    }
    catch (e: Exception)
    {
        print(e.Message);
    }
}
```

- **Auswertung:** Handler in Quellreihenfolge prüfen. Erst muss der Exception-Typ passen, dann wird der
  Filter einmal ausgewertet. Die Exception-Variable ist im Filter und im zugehörigen Handler sichtbar.
  Bei `false` (oder wenn der Filter selbst eine Exception wirft) sucht die CLR mit der ursprünglichen
  Exception weiter. Ohne passenden Handler wird sie weitergereicht.
- **.NET-Semantik:** Echte CLR-Filterregionen (`endfilter`) emittieren. Nicht in ein `if` im `catch`-Rumpf
  umschreiben: Die CLR wertet den Filter schon bei der Handler-Suche aus, bevor sie den Stack abwickelt
  und dabei innere `finally`-Blöcke ausführt. Voraussetzung ist die korrekte Ausgabe von `try`/`catch`/`finally`
  einschließlich vorzeitiger Ausstiege; den vorhandenen `return`-Fehler dabei absichern.
- **Diagnosen:** Fehlenden Filterausdruck oder Klammern am `when` melden, einen Nicht-`bool`-Ausdruck am
  Ausdruck und einen unerreichbaren Handler an seiner `catch`-Klausel (z. B. nach einem ungefilterten
  Handler desselben Typs). Ein früherer gefilterter Handler macht den späteren Handler nicht unerreichbar.
- **Abnahme:** Fixtures für passenden Typ mit `true`/`false`, Typ-Mismatch ohne Filteraufruf, mehrere Handler,
  Ausnahme im Filter und Weiterreichen ohne Treffer. Ein Laufzeittest protokolliert Filter, inneres `finally`
  und Handler in genau dieser Reihenfolge; ein Metadatentest prüft die Filterregion. Im LSP `when` nach
  der Catch-Signatur anbieten und die Exception-Variable im Filter auflösen.

### 12.4 – LINQ-Abfrageausdrücke (geplant)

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
[`readonly struct`](#122--readonly-struct-und-readonly-member-geplant) abstimmen. Abnahme: Zwei IDs
mit gleicher Basis sind auch für einen C#-Aufrufer unterschiedliche Typen und wählen verschiedene
Überladungen; eine Verwechslung wird am Argument diagnostiziert.

### 12.7 – `@MustUse` für Rückgabewerte (geplant)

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
er an dieser Stelle bereits gebunden ist. Die Annotation ist zunächst nur auf aufrufbaren Membern
und freien Funktionen mit Rückgabewert zulässig, nicht auf `none`.

Die Annotation als .NET-Metadatum ausgeben und auch über Assembly-Grenzen beachten. Die Warnung
erhält eine stabile ID und ist in Build und LSP gleich konfigurierbar. Abnahme: ignorierter Aufruf,
explizites Verwerfen und Verwendung als Argument; Diagnose auch beim Aufruf einer referenzierten
Socordia-Bibliothek.

### 12.8 – Benannte Argumente (geplant)

```sc
connect(host: server, timeout: 5<s>);
connect(server, timeout: 5<s>);
```

`name: ausdruck` bindet an den tatsächlichen Parameternamen, auch bei importierten .NET-Methoden und
Konstruktoren. Zunächst Positionsargumente vor benannten Argumenten verlangen; benannte Argumente
dürfen untereinander umsortiert werden. Optionale Parameter dürfen ausgelassen werden.
Pro Überladung zuerst Namen und Positionen auf Parameter abbilden, dann mit den bestehenden Regeln
Typen, Konvertierungen und generische Inferenz prüfen. Ausdrücke trotzdem in Quellreihenfolge und
genau einmal auswerten. Bei `params` steht das benannte Argument für das ganze Array.

Unbekannte Namen, doppelte Belegung und fehlende Pflichtargumente gezielt melden. Parameter-Completion
zeigt nur noch freie, zur Kandidatenmenge passende Namen. Abnahme: argumentbasierte Überladungswahl,
umgeordnete Argumente mit Seiteneffekten und optionale Parameter aus einer C#-Assembly.

### 12.9 – Pflichtmember bei der Konstruktion (geplant)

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

### 12.10 – Statische Interface-Verträge (geplant)

```sc
public interface IZero<T>
{
    static abstract func Zero() -> T;
}

func zero_of<T>() -> T where T : IZero<T>
{
    return T::Zero();
}
```

Implementierende Typen nennen die Schnittstelle wie gewohnt nach `:`. Die statische Methode muss
mit ihrer vollständig aufgelösten Signatur passen; eine gleichnamige Instanzmethode reicht nicht.
Aufrufe wie `T::Zero()` sind an den Generic-Constraint gebunden und werden an den konkreten Typ
weitergeleitet, nicht über eine Instanz, Reflection oder einen Interface-Typ ohne konkreten Empfänger.

Zuerst statische abstrakte Methoden implementieren, danach Operatoren und Properties für
.NET Generic Math. Statische Default-Implementierungen sind ein eigener Schritt. Abnahme:
Socordia und C# deklarieren und konsumieren denselben Vertrag; fehlende Member, Signaturfehler
und Aufrufe ohne passenden Constraint ergeben gezielte Diagnosen.

### 12.11 – Compile-Zeit-Funktionen mit `const func` (geplant)

```sc
const func is_port(value: i32) -> bool
{
    return value >= 1 && value <= 65535;
}

tag port(value: i32) where is_port(value);
```

`const func` erlaubt die Auswertung in einem Kontext, der einen Compile-Zeit-Wert verlangt, etwa
in Type-Tag-Bedingungen oder `#static_assert`. Dort müssen die Argumente zur Compile-Zeit bekannt
sein. Außerhalb solcher Kontexte bleibt dieselbe Funktion normal zur Laufzeit aufrufbar.
Zunächst lokale Bindungen, Verzweigungen, primitive Operationen und Aufrufe anderer `const func`
unterstützen. Kein I/O, keine Zeit/Zufall, kein Zugriff auf veränderlichen globalen Zustand
und keine beliebigen .NET-Aufrufe während des Builds. Schleifen und Rekursion zunächst ablehnen.

Konstantenauswertung verwendet dieselben Regeln für Typen, Kurzschluss und Überlauf wie der
normale Aufruf. Nicht auswertbare Aufrufe im konstanten Kontext melden, nie stillschweigend zur
Laufzeit auswerten. Zunächst Funktionen aus derselben Kompilation unterstützen; für Paketgrenzen
später einen überprüfbaren Vertrag definieren, ohne fremden IL-Code im Compiler auszuführen.
Abnahme: gleiche Werte zur Lauf- und Compile-Zeit, Wiederverwendung einer Bedingung in Type Tags
und `#static_assert`, Diagnose für nichtkonstante Argumente und verbotene Operationen.

### 12.12 – Postfix-Unpack `?` und nullbedingter Zugriff `!.` (geplant)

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

### 12.14 – Spread in Collection-Literalen (geplant)

```sc
let all: i32[] = [0, ..first, ..second, 99];
let values = [..(1..4), 10];
```

`..quelle` fügt die Elemente einer Sequenz an dieser Stelle des Literals ein. Das ist nur am Anfang
eines Listeneintrags Spread; `1..4` bleibt eine Range. In `[..(1..4)]` bildet die innere Range die
Quelle des äußeren Spreads. Einzelwerte und mehrere Spreads dürfen beliebig gemischt werden.

- Zunächst Arrays als Ergebnis und eindimensionale Arrays oder `IEnumerable<T>` als Spread-Quellen
  unterstützen. Auf den Ziel-Elementtyp die normalen impliziten Konvertierungen anwenden. Ohne
  Zieltyp den Elementtyp aus Einzelwerten und Spread-Elementtypen nach den Regeln normaler Literale
  bestimmen; bei fehlendem eindeutigem Typ eine explizite Typangabe verlangen.
- Einträge von links nach rechts auswerten. Jede Spread-Quelle einmal auswerten und vollständig
  enumerieren, bevor der nächste Eintrag ausgewertet wird. Das Ergebnis ist ein materialisiertes
  Array, keine verzögerte Abfrage; leere Quellen fügen nichts ein. Enumerator auch bei Fehlern
  freigeben. Mehrdimensionale Arrays und asynchrone Quellen sind zunächst nicht zugelassen.
- **Abnahme:** Reihenfolge mit Seiteneffekten, einmalige Enumeration, leere Quellen, implizite
  Elementkonvertierung und fehlerhafte Quellen mit Diagnose am Spread-Eintrag abdecken. Im LSP
  nach `..` den erwarteten Sequenztyp berücksichtigen, ohne normal geschriebene Ranges umzudeuten.

### 12.15 – Asynchrone Sequenzen (geplant)

Mit den üblichen .NET-Verträgen `IAsyncEnumerable<T>` und `IAsyncEnumerator<T>` arbeiten. Zuerst
importierte Sequenzen mit `for await` konsumieren; danach eigene asynchrone Iteratoren deklarieren.
Die Beispiele zeigen geplante Syntax.

```sc
import System.Collections.Generic;
import System.Threading.Tasks;

async func print_lines(stream: IAsyncEnumerable<string>) -> Task
{
    for await line in stream {
        print(line);
    }
}

async func read_lines() -> IAsyncEnumerable<string>
{
    let first = await read_first_line();
    yield return first;
}
```

- **Konsumieren:** `for await` nur in asynchronen Rümpfen zulassen. Quelle einmal auswerten, den
  Enumerator holen und `MoveNextAsync()` je Iteration abwarten. Nach erfolgreichem Holen des
  Enumerators `DisposeAsync()` bei regulärem Ende, `break`, `return` oder einer Exception abwarten;
  `continue` setzt die Schleife fort. Kein Puffern und kein automatisches Parallelisieren.
- **Erzeugen:** In `async func … -> IAsyncEnumerable<T>` liefert `yield return` jeweils ein Element,
  `yield break` beendet die Sequenz. Der Rumpf startet erst bei der Enumeration, nicht beim Aufruf
  der Funktion. `await` und `yield` dürfen keine Byref-like-Werte über den Unterbrechungspunkt tragen
  (Phase 12.1). Für explizite Abbruchweitergabe auch den von .NETs `WithCancellation(token)`
  gelieferten Typ über sein asynchrones Enumerationsmuster akzeptieren. Auf der Erzeugerseite
  `@EnumeratorCancellation` für den Token-Parameter unterstützen; kein impliziter Token aus der Umgebung.
- **Abnahme:** C#- und Socordia-Sequenzen in beiden Richtungen verwenden. Prüfen, dass der Rumpf
  verzögert startet, Elemente schrittweise ankommen und der Enumerator bei `break`, Exception und
  Abbruch genau einmal asynchron freigegeben wird. Fehler für synchrone Rümpfe, nicht asynchron
  enumerierbare Quellen und falsche Elementtypen an der betroffenen Stelle melden. LSP-Completion
  bietet `await` nach `for` in asynchronen Rümpfen an und kennt den Typ der Schleifenvariable.

Abhängigkeiten: `async`/`await` aus Phase 9, korrekte Ausgabe von `try`/`finally` für asynchrone
Freigabe und für die Erzeugerseite die Iterator-Syntax aus Phase 12. Asynchrone LINQ-Abfragen
bleiben ein eigener Schritt.

### 12.16 – Aufruferinformationen für Argumente (geplant)

Die folgenden Annotations füllen ausgelassene optionale `string`-Parameter am Aufrufort:

```sc
import System.Runtime.CompilerServices;

func check(condition: bool, @CallerArgumentExpression("condition") expression: string = "")
{
    if (!condition) { print(expression); }
}

func report(value: i32, @CallerArgumentName("value") name: string = "")
{
    print(name);
}

check(total > limit);      // expression: "total > limit"
report(invoice_total);    // name: "invoice_total"
report(order.Total);      // name: "Total"
report(invoice_total + 1); // kein einzelner Name: Standardwert ""
```

- **`@CallerArgumentExpression("condition")`** nutzt den .NET-Vertrag: Aus dem übergebenen
  Argument wird der geschriebene Ausdruck übernommen, bei `check(condition: total > limit)`
  also `total > limit` ohne Argumentlabel. Der eigentliche Ausdruck wird wie bisher genau
  einmal ausgewertet. Die .NET-Annotation konsumieren und emittieren, damit C#- und Socordia-Aufrufe
  in beide Richtungen funktionieren.
- **`@CallerArgumentName("value")`** ist eine Socordia-Erweiterung. Sie liefert den geschriebenen
  Namen eines einfachen Bezeichners oder des letzten Members eines direkten Feld-/Property-Zugriffs,
  nicht den Parameternamen oder das Argumentlabel. Bei Aufrufen, Literalen und zusammengesetzten
  Ausdrücken bleibt der deklarierte Standardwert. Den Vertrag als Socordia-Metadatum über
  Assembly-Grenzen transportieren; C# füllt diesen Parameter nicht automatisch.
- **Bindung und Diagnosen:** Die Annotation verweist auf einen anderen existierenden Parameter
  derselben Signatur. Ungültige Namen, widersprüchliche Aufrufer-Annotations und nicht optionale
  oder nicht als `string` deklarierte Empfänger an der Annotation melden. Erst nach der
  Überladungswahl und Zuordnung benannter Argumente einsetzen. Ein explizit übergebener Text
  hat Vorrang; wurde das referenzierte Argument ebenfalls ausgelassen, gilt der deklarierte
  Standardwert.
- **Abnahme:** Tests für Positions- und benannte Argumente, Ausdrücke mit Nebenwirkungen, explizite
  Überschreibung und fehlenden Namen. C#-Interop für `@CallerArgumentExpression` und einen
  Socordia-Bibliotheks-Roundtrip für `@CallerArgumentName` prüfen. Im LSP bei der Annotation
  Parameternamen derselben Signatur vorschlagen.

### 12.17 – .NET-Events (geplant)

Events sind eigene Member mit einem Delegate-Typ, keine öffentlich lesbaren Delegate-Felder.
Die erste Stufe unterstützt feldbasierte Instanz-Events in Klassen und das Abonnieren importierter
.NET-Events. Die Syntax im Beispiel ist geplant:

```sc
public delegate ChangeHandler(value: i32) -> none;

public class Counter
{
    public event Changed: ChangeHandler;

    public func Notify(value: i32)
    {
        self.Changed(value);
    }
}

func subscribe(counter: Counter, handler: ChangeHandler)
{
    counter.Changed += handler;
}

func unsubscribe(counter: Counter, handler: ChangeHandler)
{
    counter.Changed -= handler;
}
```

- **Abonnieren und abmelden:** `+=` und `-=` rufen bei Events direkt die CLR-Accessoren `add_Changed`
  bzw. `remove_Changed` auf; kein Lesen und Zurückschreiben wie bei normaler zusammengesetzter
  Zuweisung. Empfänger und Handler werden je einmal in Quellreihenfolge ausgewertet. Delegate-
  Kombination und Entfernung folgen .NET, auch bei Mehrfachanmeldungen. Statische importierte
  Events verwenden den üblichen Zugriff `Typ::Event`.
- **Auslösen:** Nur der deklarierende Typ kann ein eigenes feldbasiertes Event direkt aufrufen.
  Dazu einmal einen Snapshot des gespeicherten Delegates lesen; ohne Abonnenten ist der Aufruf
  wirkungslos und seine Argumente werden nicht ausgewertet. Handler laufen synchron in
  Anmeldereihenfolge; eine Handler-Exception wird wie bei einem normalen Multicast-Delegate
  weitergereicht. Abgeleitete Klassen nutzen zum Auslösen bei Bedarf eine bereitgestellte Methode.
- **.NET-Interop:** Eine echte CLR-Event-Zeile mit `add`-/`remove`-Accessoren, passender
  Sichtbarkeit und privatem Backing Field emittieren. Gleichzeitiges An- und Abmelden darf keine
  Aktualisierungen verlieren. Importierte Events über ihre Metadaten auflösen, ohne einen
  bestimmten Speicher oder eine bestimmte Implementierung der Accessoren vorauszusetzen.
- **Diagnosen und LSP:** Nicht-Delegate-Typen, inkompatible Handler sowie Auslösen, Lesen oder direkte
  Zuweisung von außen am jeweiligen Memberzugriff melden. Completion kennzeichnet Events als solche
  und bietet nach `+=` bzw. `-=` passende Handler an; Hover zeigt die Delegate-Signatur.
- **Abnahme:** C# abonniert ein Socordia-Event und umgekehrt. Fixtures prüfen Abmeldung,
  Mehrfachanmeldung, Aufruf ohne Abonnenten und verbotenen Zugriff von außen. Ein Metadatentest
  prüft den Event-Eintrag und die Accessoren. Eigene statische Events, Interface-Events und
  benutzerdefinierte `add`-/`remove`-Accessoren folgen separat.

### 12.18 – Standard-Typargumente (geplant)

```sc
public class Cache<K, V = string>
{
}

let cache = Cache<i32>::new();
let numbers = Cache<i32, i64>::new();
```

`Cache<i32>` bezeichnet genau denselben Typ wie `Cache<i32, string>`. Defaults dürfen nur am Ende
der Typparameterliste stehen und dürfen sich auf frühere Typparameter beziehen (`Pair<T, U = T>`).
Ein explizites oder eindeutig inferiertes Argument hat Vorrang. Bei generischen Aufrufen zuerst
innerhalb jedes Kandidaten inferieren, dann nur unbelegte Parameter mit Defaults füllen. Eine
mehrdeutige oder ungültige Inferenz nicht mit einem Default verdecken. Constraints auf den
vervollständigten Argumenten prüfen; explizit vollständig geschriebene Typen wie bisher auflösen.
Sind mehrere Deklarationen erst durch Defaults anwendbar und gleich gut, eine Mehrdeutigkeit melden.

- Zuerst Klassen, Structs und Interfaces, danach Funktionen, Methoden und Mixins. Enums bleiben
  nicht generisch; generische Unions sind nicht Teil dieses Vorhabens.
- Keine zusätzliche CLR-Arity oder Wrapper-Typen erzeugen. Defaults für Socordia-Konsumenten als
  eigenes Metadatum transportieren, für Mixins auch in der vorhandenen Template-Repräsentation
  erhalten. C#-Aufrufer geben weiterhin alle Typargumente an.
- **Abnahme:** expliziter und verkürzter Typ haben dieselbe CLR-Identität; Inferenz gewinnt gegen
  Defaults; ein Default mit früherem Typparameter funktioniert auch über eine Bibliotheksgrenze.
  Fehler für fehlende Pflichtargumente, ungültige Default-Reihenfolge und verletzte Constraints
  prüfen. Im LSP Defaults in Signaturhilfe und Hover als `V = string` anzeigen.


## Phase 13 – Mixins (offene Erweiterungen)

Die umgesetzten Schritte stehen in [implemented.md](./implemented.md#mixins--phase-13-schritte-1-bis-5-aus-roadmapmd).

- Definition für generierte Mitglieder aus referenzierten Bibliotheken anbieten. Der Mixin-Quelltext steckt in den
  Assembly-Metadaten und hat keinen Dateipfad; dafür etwa ein schreibgeschütztes virtuelles Dokument anbieten.
- Ob generische Mixins auch `where`-Constraints auf ihren Typparametern erhalten sollen.

### 13.1 – Member-Anforderungen mit `requires` (geplant)

`requires` prüft neben Schnittstellen auch konkrete Member des Zieltyps. Anforderungen beschreiben
einen Vertrag und generieren selbst keine Member. Vorgeschlagene Form im Mixin-Rumpf:

```sc
mixin Described for class, struct
{
    requires func format(value: i32) -> string;
    requires let Count: i32;
    requires prop Label: string { get; }

    func describe() -> string
    {
        return self.Label + ": " + self.format(self.Count);
    }
}
```

- **Abgleich:** Methoden anhand von Name, Parameter- und Rückgabetypen und Parametermodi wie `out` prüfen;
  eine andere Überladung oder ein bloß implizit konvertierbarer Typ genügt nicht. Felder müssen mit Typ
  und geforderter Schreibbarkeit (`requires let mut`) passen. Properties benötigen den angegebenen Typ
  und mindestens die geforderten Accessoren (`get` bzw. `set`). `static` wird explizit verlangt, sonst
  gilt die Anforderung für einen Instanzmember.
- **Member-Suche:** Zugängliche eigene, geerbte und andere Mixins entstammende Member zählen, unabhängig
  von der Reihenfolge in `includes`. Ein vom anfordernden Mixin selbst erzeugter Member erfüllt
  dessen Vertrag nicht. Signaturen nach Auflösung von `SELF`, Typargumenten und Typnamen semantisch
  prüfen, nicht als Text vergleichen. Bestehende Schnittstellen-Anforderungen bleiben gültig.
- **Diagnosen:** Fehler am betreffenden `includes`-Eintrag melden. Die Meldung nennt Mixin, Zieltyp und
  die erwartete Signatur; zwischen fehlendem Member, falscher Signatur, fehlendem Accessor und fehlender
  Zugänglichkeit unterscheiden. Auch bei importierten Mixins müssen Anforderungen erhalten bleiben.
- **Abnahme:** Fixtures für passend überladene, geerbte und durch ein anderes Mixin gelieferte Member
  sowie für falschen Rückgabetyp, nicht vorhandenen Setter und nicht erfüllte Schreibbarkeit.
  Einen Bibliotheks-Roundtrip für Mixin-Anforderungen und die LSP-Completion nach `requires` mitprüfen.

## Phase 17 – Diagnose-Steuerung im Build (geplant)

Ziel: MSBuild-übliche Steuerung von Warnungen und Fehlern im Compiler-Build.

- `TreatWarningsAsErrors`, `WarningsAsErrors` und `NoWarn` aus den Projekt-/SDK-Eigenschaften in `SocordiaBuildTask` → `DriverSettings` durchreichen; in `Socordia.CoreCompile.targets` verdrahten.
- CLI-Optionen `--warn-as-error` und `--nowarn` in `DriverSettings`/`Program.cs`.
- Severity-Anhebung auf Compiler- und Analyzer-Meldungen (`PrintErrorsStage` und `AnalyzerRunner.ToMessage`) anwenden, bevor `Log.LogError`/`Log.LogWarning` fällt.
- Tests in `BuildTaskTests`/`CompilerCompatibility.Tests` für alle drei Eigenschaften (Warnung → Fehler, unterdrückte ID).

Abhängigkeit: keine.

## Phase 18 – Diagnose-Unterdrückung in der Sprache (geplant)

Ziel: Einzelne Meldungen lokal abschalten, ohne projektweites `NoWarn`.

- **Syntax:** `@Supress("SOC900")` als Annotation an der betroffenen Deklaration. Das Stringliteral bezeichnet eine
  Diagnose-ID; kein `#pragma`. Datei- und Blockunterdrückung sind nicht Teil dieses Entwurfs.
- Bestehenden Parser und AST für Annotationen verwenden. IDs prüfen und die Unterdrückung auf Diagnosen
  innerhalb der annotierten Deklaration beschränken.
- Anwendung in `PrintErrorsStage` und im LSP (`DiagnosticsFilter`), dabei bleiben `.editorconfig`-Severities führend.
- Tests: Die angegebene Diagnose verschwindet innerhalb der Deklaration, bleibt außerhalb sichtbar, und andere
  Diagnose-IDs sind nicht betroffen. Build und LSP verhalten sich gleich.

Abhängigkeit: Phase 17 (gemeinsame Diagnose-Pipeline).

## Phase 19 – XML-Dokumentation erzeugen (geplant)

Ziel: `DocComment` als `.xml`-Datei neben der Assembly ausgeben, wie in C#.

- Option `--documentation` in `DriverSettings`; MSBuild-Eigenschaft `GenerateDocumentationFile` in `Socordia.CoreCompile.props/targets` und im Task durchreichen.
- `DocComment` (wird in `Parser.ParsePoints.cs` am `Declaration` gespeichert) für Typen, Member und Parameter in ein XML-Dokument schreiben; eigener Stage oder Erweiterung von `SaveModuleStage`.
- Namen/IDs nach MSBuild-Konvention (Member-ID) bilden; Tests prüfen erzeugte XML.
- Mit LSP-Hover (`LSP/Core/DocComments.cs`) abgleichen.

Abhängigkeit: keine.

### 19.1 – Statische HTML-API-Dokumentation für Bibliotheken (geplant)

Der Compiler erzeugt auf Wunsch eine statische API-Dokumentation, die sich lokal öffnen oder als
Website veröffentlichen lässt. XML bleibt ein separates Ausgabeformat. Beide Formate verwenden
dieselben gebundenen Deklarationen, Doc-Kommentare und Member-IDs.

```shell
scc doc src\MyLibrary.scs --library --format html --output api-docs
```

- **Umfang:** `index.html` mit Modulübersicht sowie Seiten für öffentliche Typen und freie Funktionen.
  Öffentliche und geschützte Member dokumentieren, soweit ihr deklarierender Typ Teil der öffentlichen
  API ist. Signaturen in Socordia-Schreibweise anzeigen, einschließlich Typparametern, Constraints,
  Überladungen und optionalen Parametern. Private und interne Implementierungsdetails weglassen.
- **Inhalte und Links:** Vorhandene Doc-Kommentare für Zusammenfassung, Parameter, Rückgabewerte
  und Beispiele rendern. `cref`-Verweise auf Symbole derselben Bibliothek verlinken; externe Verweise
  zunächst als Text anzeigen. Auch undokumentierte öffentliche Symbole aufführen. Bei Überladungen
  aus den Member-IDs stabile, eindeutige Anker bilden.
- **Ausgabe:** Relative Links und lokale CSS-Dateien, kein Server und keine externen Assets nötig.
  Doc-Kommentare und Quelltext als Daten behandeln: HTML-Zeichen escapen und nur bekannte
  Dokumentations-Tags in HTML übersetzen. Dieselbe Eingabe erzeugt dieselbe Ausgabe. Bei Compilerfehlern
  keine neue oder teilweise erzeugte Dokumentation veröffentlichen.
- **Abnahme:** Eine Beispielbibliothek mit freien Funktionen, generischen Typen, Überladungen und
  `cref` dokumentieren. Prüfen, dass Links lokal auflösbar sind, interne Member fehlen und HTML aus
  Kommentaren nicht als aktiver Code ausgegeben wird. Zwei Läufe vergleichen und sicherstellen, dass
  der HTML-Befehl weder DLL noch PDB erzeugt.

Abhängigkeit: gemeinsames Dokumentationsmodell aus Phase 19 und `scc doc` aus Phase 24. Ein automatischer
HTML-Export im MSBuild-Build kann später optional auf dieselbe Ausgabe aufsetzen.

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

Ziel: Kompilieren, Prüfen und Formatieren lokal und in CI, ohne bestehende Compiler-Aufrufe zu brechen.

| Befehl | Vertrag |
| --- | --- |
| `scc build <Dateien>` | Baut eine Assembly wie der bisherige Datei-Compiler. Bestehende Aufrufe ohne Unterbefehl und mit bisherigen Optionen funktionieren weiter; die MSBuild-Task behält ihren direkten Aufruf. |
| `scc check <Dateien>` | Prüft dieselben Quelltext-, Typ- und Analyzer-Fehler wie `build`, einschließlich Funktionsrümpfen und Constraints. Keine Optimierung, keine Ausgabe von DLL, PDB oder XML. |
| `scc format <Dateien> [--check]` | Nutzt denselben Formatter und dieselben `.editorconfig`-Optionen wie der LSP. Schreibt standardmäßig nur geänderte Dateien; `--check` nennt sie, ohne zu schreiben. Syntaktisch ungültige Dateien nicht überschreiben. |
| `scc run <Projekt.scsproj> [-- <Argumente>]` | Delegiert den Projekt-Build und Programmstart an `dotnet run --project`. Argumente nach `--` gehören zum Programm; dessen Ausgabe und Exit-Code bleiben erhalten. |
| `scc watch <Projekt.scsproj> [-- <Argumente>]` | Delegiert an `dotnet watch` für das Projekt. Änderungen an Quellen, Projektdatei und Referenzen über deren Projektgraph erkennen; keine eigene Watch-/Hot-Reload-Logik. `Ctrl+C` beendet auch den Kindprozess. |
| `scc doc <Dateien> [--format xml\|html] --output <Pfad>` | Schreibt nur Dokumentation: standardmäßig XML in eine Datei (Phase 19), mit `--format html` statische API-Seiten in ein Verzeichnis (Phase 19.1). Für Bibliotheken `--library` verwenden. |
| `scc --version`, `scc <Befehl> --help` | Zeigt Paketversion bzw. befehlsspezifische Hilfe ohne Zugriff auf Quelldateien. |
| `scc repl` | Eigener späterer Schritt: zunächst Ausdrücke und Deklarationen mit Sitzungszustand sowie `:reset` und `:quit`. Vorab Ausführung und Zustand prototypisch klären; erfolgreiche frühere Eingaben dürfen nicht bei jeder Zeile erneut Seiteneffekte auslösen. |

**Diagnosen und Exit-Codes:** `build`, `check` und `doc` teilen die Diagnosen und die relevanten Optionen aus
Phase 17/19/20. Bei `--error-format json` steht genau ein JSON-Dokument auf stdout, mit Schemaversion und
einer Liste aus stabiler Diagnose-ID (falls vorhanden), Schweregrad, Text und optionaler Datei/Spanne
(1-basiert, Ende exklusiv). Status- und Debug-Ausgaben dürfen den JSON-Stream nicht verunreinigen. Im
Textmodus gehen Diagnosen nach stderr. Für die neuen lokalen Befehle: `0` Erfolg, `1` Prüf-/Buildfehler
oder Formatabweichung, `2` ungültiger Aufruf. Warnungen allein sind kein Fehler, außer sie sind zu Fehlern
hochgestuft. Bestehende Aufrufe und die delegierten Prozess-Exit-Codes ändern sich dadurch nicht.

**Reihenfolge und Abnahme:** Zuerst Befehlsrouting und das gemeinsame Diagnoseformat mit Prozess-Tests
(Altaufruf, Hilfe, JSON ohne Bei-Ausgaben). Dann `check` gegen `build` auf denselben fehlerhaften Quellen
vergleichen und ein leeres Ausgabeverzeichnis nachweisen. Anschließend Formatierungsparität mit dem LSP
und unveränderte Dateien bei `--check` prüfen. Danach `run`/`watch` mit Beispielprojekt (Argumente,
Neustart, Abbruch) und `doc` nach Phase 19. `check` und `format` brauchen keinen Compiler-Server aus Phase 23.

## Phase 25 – Semantisches Modell für Analyzer (geplant)

Ziel: Analyzer können fragen, **welches** Symbol oder **welcher** Typ an einer Stelle gemeint ist.
Build, `scc check` und Editor liefern für dieselben Quellen, Optionen und Referenzen dasselbe Ergebnis.

**Öffentlicher Vertrag:** `AnalysisContext` erhält ein optionales, schreibgeschütztes `SemanticModel`.
Bestehende Analyzer, der vorhandene Konstruktor und `ITypeContractProvider` bleiben binär kompatibel.
Die erste Version liefert:

| Abfrage | Ergebnis |
| --- | --- |
| `GetDeclaredSymbol(knoten)` | Symbol einer Deklaration, etwa Typ, Member, Feld, Property, Parameter oder lokale Variable. |
| `GetSymbolInfo(knoten)` | Tatsächlich gebundenes Symbol bzw. die gewählte Überladung eines Aufrufs; bei Mehrdeutigkeit Kandidaten statt eines willkürlichen Treffers. |
| `GetTypeInfo(knoten)` | Typ eines Ausdrucks oder geschriebenen Typnamens, ggf. Zieltyp nach impliziter Konvertierung; generische Typargumente sowie Unit-Typen/-Gruppen bleiben erkennbar. |
| `LookupSymbols(position, name)` / `GetMembers(typ)` | Sichtbare Symbole an einer Position bzw. Member mit Typ, Signatur, Zugänglichkeit und Herkunft. |

Ergebnisse haben innerhalb eines Projekt-Snapshots eine stabile Identität. „Nicht gebunden“,
„mehrdeutig“ und „Host stellt kein Modell bereit“ sind unterscheidbar. Keine veränderbaren AST-/IR-Objekte
oder Cilica-Typen als öffentliche Symbole herausgeben; für generierten Code auf die Ursprungsstelle
verweisen, soweit vorhanden.

**Reihenfolge und Abnahme:**

1. Compiler-Bindung als Quelle für das Modell nutzen: Deklarationen und geladene Referenzen erfassen,
   dann Bindungen aus Typauflösung und Rumpfprüfung übernehmen, bevor die Optimierung Symbole umschreibt.
   Die aktuelle frühe Analyzer-Stage behält reine AST-Regeln; Modell-Regeln erst nach der Bindung
   und vor der Diagnoseausgabe ausführen, jede Regel höchstens einmal je Dokument.
2. Den Snapshot auch im LSP nutzen, einschließlich nicht gespeicherter Änderungen, Referenzen und
   Default-Imports. Bei unvollständigem Quelltext Teilergebnisse liefern; keinen zweiten Binder im
   LSP pflegen. Snapshot bei Änderungen an Quellen, Optionen oder Referenzen verwerfen.
3. Tests für gleichnamige und verdeckte Symbole, Imports aus Referenzen, generische
   Überladungswahl, Unit-Typen und unvollständigen Editor-Code. Einen gegen die alte API gebauten
   Analyzer unverändert laden. Als Pilot eine bestehende Regel (z. B. unbenutzter Import) an dieselben
   gebundenen Symbole anschließen und Diagnose-ID sowie Spanne in Build und LSP vergleichen.

Abhängigkeit: keine neue Sprachsyntax. Das Modell ist Grundlage für Phase 26/27; die ersten Abfragen
benötigen weder den Compiler-Server noch vollständige Datenflussanalyse.

## Phase 26 – Weitere Built-in-Analyzer (geplant)

Ziel: Auffälligen, aber gültigen Code früh melden. Sprachfehler wie inkompatible Units oder verbotene
Nullable-Zuweisungen bleiben Compilerdiagnosen; Analyzer sollen sie nicht doppelt melden.

| Regel und Beispiel | Grenze und möglicher Fix |
| --- | --- |
| **Privates Feld wird nur geschrieben:** Ein Cache-Feld wird im Konstruktor und beim Update gesetzt, aber nirgends gelesen. | Symbolabgleich projektweit; öffentliche Felder und erkennbare Reflection-/Layout-Verträge auslassen. Keinen Lösch-Fix anbieten, wenn Schreibzugriffe Seiteneffekte haben. |
| **Privater Typ wird nicht verwendet:** Ein interner Hilfstyp ist nur deklariert, aber weder in einer Signatur noch durch Konstruktion oder als Typargument referenziert. | Nur in nicht öffentlich zugänglichem, vollständig aufgelöstem Code melden; exportierte Typen und erkennbare Einstiegspunkte für Reflection auslassen. Zunächst kein automatisches Löschen. |
| **Konstante Verzweigung:** Bei `if (2 + 2 == 4)` ist der alternative Zweig nie erreichbar. | Gebundene Compile-Zeit-Konstanten verwenden; nicht zusätzlich die bereits gemeldete unerreichbare Anweisung markieren. Fix nur, wenn er Gültigkeitsbereich, Kommentare und Seiteneffekte erhält. |
| **Sich auffällig mischende Units:** `let distance = 1<m> + 2<cm>;` ist mit vorhandener Regel gültig, rechnet aber implizit in die Unit links um. | Opt-in-Hinweis auf die implizite Umrechnung, kein zweiter Fehler bei fehlender Regel. Fix nur, wenn ein expliziter Cast exakt dieselbe Regel und denselben Ergebnistyp bewahrt. |
| **`async` ohne `await`:** Eine asynchrone Methode gibt sofort einen Wert zurück und hat im eigenen Rumpf kein `await`. | Erst nach Phase 9. `await` in einem verschachtelten Rumpf zählt nicht; kein automatisches Entfernen von `async`, wenn sich Vertrag oder Exception-Verhalten ändern können. |
| **Unnötige Nullprüfung:** Nach einer nachweisbaren Nicht-null-Prüfung wird derselbe unveränderte Wert im selben Pfad noch einmal gegen null geprüft. | Erst nach zuverlässiger Nullable-Flussanalyse aus Phase 12. Einen tatsächlich verletzten `notnull`-Constraint meldet weiterhin der Compiler. |

Zuerst Feld-/Typnutzung und konstante Verzweigungen, danach die fachspezifischen und später verfügbaren
Regeln. Jede Regel erhält eine stabile ID, `.editorconfig`-Kategorie und einen Standard-Schweregrad.
Dieselbe Registrierung liefert die Diagnosen in `AnalyzerRunner` und im LSP. Code-Fixes nur anbieten,
wenn sie die Semantik erhalten; der LSP bietet sie an, der Build verändert keine Dateien. Pro Regel
einen Treffer, einen plausiblen Nichttreffer sowie ID und Quellspanne in Build und Editor prüfen;
bei einem Fix auch den bearbeiteten Code erneut prüfen.

## Phase 27 – Analyzer-Pakete, Templates und NuGet-Konvention (geplant)

Ziel: Drittanbieter können Analyzer und Refactorings paketieren.

- Offen: Schema für `<SocordiaAnalyzer>` in `Rules/Socordia.ProjectItemsSchema.xaml` ergänzen.
- Offen: `dotnet new`-Template auch für reine Refactoring-Anbieter (`IRefactoringProvider`) erwägen.

Abhängigkeit: Phase 25 (stabile API) für weitere Vorlagen und das Schema.

## Phase 28 – Source-Generatoren (geplant)

Ziel: Compile-Zeit-Codeerzeugung aus Annotationen, unabhängig von Makros und Mixins.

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
- Bibliotheksgrenze mitprüfen: Makros, Mixins und Units reisen über `MacroLibAttribute`/`MeasureAttribute`; Tests über eine Assembly-Grenze.

Abhängigkeit: Phase 12/29 bei Sprachbezug.

## Phase 31 – Echter Debugger (geplant)

Ziel: Breakpoints, Stepping und Locals auf der kompilierten .NET-Assembly.

- Den `MockRuntime` im Debug-Adapter (`VSCode-Extension/DebugAdapter`) durch einen echten Runner ersetzen; Socordia emittiert IL mit PDB (`DebugSymbols` in `SaveModuleStage`).
- DAP-Anfragen `launch`, `setBreakpoints`, `stackTrace`, `scopes`, `variables`, `next`, `continue` auf Basis von PDB und Quelldateien umsetzen.
- Build vor dem Launch (wie `dotnet run`) und Tests/Handprobe mit einem Fixture.

Abhängigkeit: PDB-Qualität aus Phase 19/20; `DebugLocations.cs` existiert.

## Phase 33 – LSP-Ergänzungen (geplant)

Ziel: Editorerlebnis vervollständigen; der LSP deckt bereits Semantic Tokens, Inlay-/Inline-Hints, Call-/Type-Hierarchy, CodeLens, Folding, Rename, Formatierung und die 22 Diagnosen mit Code Fixes ab.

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



