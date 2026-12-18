# Socordia – Roadmap

Stand: 2026-12-16 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (6 offen), den Projektdateien der geklonten Repos und der SDK-Analyse.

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

## Phase 10 – Pattern Matching (geplant, später)

Sprachstufe: 2 (neue Muster-Syntax; Vollständigkeitsprüfung für `match`).

Ziel: Muster-Matching wie in C#, sowohl für Werte im Code als auch in Macros. In Macros soll direkt auf AST-Knoten gematcht werden können, ohne dass die Knotenstruktur von Hand geprüft wird.

Geplant:
- `match` mit Mustern (Konstante, Typ, Eigenschaft, Tupel, Bereich), einmal als Anweisung und einmal als Ausdruck wie die beiden C#-`switch`-Formen. Der Compiler prüft die Vollständigkeit (Exhaustiveness) für beide Formen.
- is-Muster in Bedingungen, inklusive Bindung einer Variable (if (x is Call c)).
- Muster auf AST-Knoten in Macros, z. B. ein Muster auf einen Aufruf mit bestimmten Argumenten.

Offen (noch nicht entschieden):
- Welche Muster-Formen zuerst umgesetzt werden.
- Ob Muster-Matching auf Knoten über die Typen von AstNode oder über eine eigene Muster-Syntax für Macros läuft.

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

### 12.2 – `readonly struct` und `readonly`-Member (geplant)

Sprachstufe: 2 (neue Modifizierer `readonly struct`, `readonly func`, `readonly get`).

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

Sprachstufe: 2 (CLR-Filterregionen müssen von der Codegenerierung erzeugt werden).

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

Sprachstufe: 3. Experimentell, bis die Darstellung mit `readonly struct` (12.2) abgestimmt ist.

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
er an dieser Stelle bereits gebunden ist. Die Annotation ist zunächst nur auf aufrufbaren Membern
und freien Funktionen mit Rückgabewert zulässig, nicht auf `none`.

Die Annotation als .NET-Metadatum ausgeben und auch über Assembly-Grenzen beachten. Die Warnung
erhält eine stabile ID und ist in Build und LSP gleich konfigurierbar. Abnahme: ignorierter Aufruf,
explizites Verwerfen und Verwendung als Argument; Diagnose auch beim Aufruf einer referenzierten
Socordia-Bibliothek.

### 12.8 – Benannte Argumente (geplant)

Sprachstufe: 2 (neue Aufrufsyntax `name: ausdruck`).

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

### 12.10 – Statische Interface-Verträge (geplant)

Sprachstufe: 3 (setzt Mitgliedsverträge in Interfaces voraus).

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

### 12.14 – Spread in Collection-Literalen (geplant)

Sprachstufe: 2 (neue Literal-Syntax `..`).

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

Sprachstufe: 3 (setzt `async` und `yield` aus Phase 34 voraus).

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

## Phase 13 – Mixins (offene Erweiterungen)

Sprachstufe: 2 für `requires` und die generierten Mitglieder aus Bibliotheken. Die offenen `where`-Constraints bei generischen Mixins sind experimentell.

Die umgesetzten Schritte stehen in [implemented.md](./implemented.md#mixins--phase-13-schritte-1-bis-5-aus-roadmapmd).

- Definition für generierte Mitglieder aus referenzierten Bibliotheken anbieten. Der Mixin-Quelltext steckt in den
  Assembly-Metadaten und hat keinen Dateipfad; dafür etwa ein schreibgeschütztes virtuelles Dokument anbieten.
- Ob generische Mixins auch `where`-Constraints auf ihren Typparametern erhalten sollen.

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

## Phase 24 – scc-CLI ausbauen (geplant)

Ziel: Kompilieren, Prüfen und Formatieren lokal und in CI, ohne bestehende Compiler-Aufrufe zu brechen.

| Befehl | Vertrag |
| --- | --- |
| `scc build <Dateien>` | Baut eine Assembly wie der bisherige Datei-Compiler. Bestehende Aufrufe ohne Unterbefehl und mit bisherigen Optionen funktionieren weiter; die MSBuild-Task behält ihren direkten Aufruf. |
| `scc check <Dateien>` | Prüft dieselben Quelltext-, Typ- und Analyzer-Fehler wie `build`, einschließlich Funktionsrümpfen und Constraints. Keine Optimierung, keine Ausgabe von DLL, PDB oder XML. |
| `scc format <Dateien> [--check]` | Nutzt denselben Formatter und dieselben `.editorconfig`-Optionen wie der LSP. Schreibt standardmäßig nur geänderte Dateien; `--check` nennt sie, ohne zu schreiben. Syntaktisch ungültige Dateien nicht überschreiben. |
| `scc doc <Dateien> [--format xml\|html] --output <Pfad>` | Schreibt nur Dokumentation: standardmäßig XML in eine Datei (Phase 19), mit `--format html` statische API-Seiten in ein Verzeichnis (Phase 19.1). Für Bibliotheken `--library` verwenden. |
| `scc --version`, `scc <Befehl> --help` | Zeigt Paketversion bzw. befehlsspezifische Hilfe ohne Zugriff auf Quelldateien. |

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
und unveränderte Dateien bei `--check` prüfen. Danach `doc` nach Phase 19. `check` und `format` brauchen keinen Compiler-Server aus Phase 23.

**Offen aus Phase 33:** Refactorings wie Rename bleiben LSP-spezifisch, bis eine Workspace-Abstraktion für die CLI
existiert; das ist eine eigene Aufgabe. Code-Fixes für die Analyzer aus Phase 26 folgen, sobald diese implementiert
sind. Die Belege der umgesetzten Teile von Phase 33 stehen in [implemented.md](./implemented.md).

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

## Phase 34 – `yield return` mit generierter Zustandsmaschine (geplant, viel später)

Sprachstufe: 3 (neues Schlüsselwort `yield` und Zustandsmaschine).

Ziel: Iteratoren wie in C#: Eine Funktion mit `yield return` liefert ihre Werte schrittweise und der Compiler erzeugt dafür eine Zustandsmaschine statt einer gewöhnlichen Methode.

- Syntax/Parser/AST: `yield return <wert>;` und optional `yield break;`; `yield` nur im Rumpf eines Iterators, der `IEnumerable<T>`/`IEnumerator<T>` (und die nicht-generischen Varianten) zurückgibt; klare Fehler außerhalb davon.
- Semantik: Der Aufruf startet den Rumpf noch nicht; erst `MoveNext` führt bis zum nächsten `yield` aus. Lokale Variablen und Parameter, die über ein `yield` hinweg leben, werden in Felder der Zustandsmaschine gehoben; Schleifen, Verzweigungen, `try`/`finally`, `defer` und Ausnahmen über Suspendierungspunkte müssen erhalten bleiben.
- Codegen: Vom Compiler generierter Typ implementiert `IEnumerable<T>`/`IEnumerator<T>` mit Zustandsfeld, `MoveNext`, `Current`, `Dispose` und `GetEnumerator`; `yield break` beendet mit `MoveNext == false`. Die Kombination mit `async`/`await` und Runtime-Async wird erst in einer späteren Ausbaustufe festgelegt.
- Ausgabe und Werkzeuge: PDB-Sequenzpunkte an den Suspensionspunkten, verständliche Diagnosen für ungültige Rückgabetypen und `yield`-Nutzung; LSP-Completion für `yield`, Hover und Semantik; Tests mit `foreach`, manuellen `MoveNext`-Aufrufen, verschachtelten Schleifen, mehreren Iteratoren und Ausnahmen.
- Abhängigkeit: Phase 19/20 (PDB und Codegen-Qualität), Phase 12 (BCL-Generika und Interfaces); bewusst weit nach den aktuellen Phasen einsortiert.

## Phase 36 – Pipeline-Operator (geplant)

Sprachstufe: 2 (neuer Operator `|>`). Experimentell, bis die Lowering-Reihenfolge mit Analyzern geklärt ist.

Ziel: Verkettung von Aufrufen von links nach rechts, damit verschachtelte Aufrufe lesbar werden. `x |> f() |> g(y)` entspricht `g(f(x), y)`.

- Syntax `|>` im Lexer und Parser; der linke Ausdruck wird als erstes Argument des rechten Aufrufs eingesetzt.
- Typprüfung: Der linke Ausdruck muss zum ersten Parameter der rechten Funktion passen; sonst eine klare Diagnose.
- Lowering in `Driver.Compile` vor der Validierung, damit Analyzer und LSP den entstandenen Aufruf sehen.
- LSP: Hover und Definition auf der rechten Seite des Operators funktionieren wie bei normalen Aufrufen.
- Tests: einfache Kette, gemischte Kette mit Methodenaufrufen, Typfehler mit Diagnose, Verschachtelung mit Klammern.

Abhängigkeit: Phase 12 (Funktionsreferenzen und Generika), sonst keine.

## Phase 38 – Blocker für die Selbstübersetzung (geplant)

Ziel: Die Lücken schließen, die beim Portieren des Compilers in Socordia auftreten. Quelle: [bootstrap-plan.md](./bootstrap-plan.md), Abschnitt 3. Die Punkte stammen aus Probeläufen mit dem gebauten `scc`. Die Reihenfolge folgt der Welle 1 des Plans.

- [x] **Bit-Operatoren (G4):** `&`, `|`, `^`, `<<`, `>>`, `**` und `~` laufen für Ganzzahlen (siehe unten und Proposal [bit-and-power-operators](../../Proposals/planned/bit-and-power-operators.md)). `~` auf einen Zahlentyp ist das bitweise Nicht und behält den Typ; ein Typ mit `bitwise_not` ruft seinen Operator. Fixture `bitwise-not.scs`.
- [ ] **`??` und `T?` (G5):** `a ?? b` und `string?` werden nicht geparst. Entscheidung mit den Proposals `none-operator` und `postfix-unpack-and-null-conditional`.
- [x] **Exceptions als Objekte (G7):** `throw` nimmt jeden Wert, dessen Typ von `System.Exception` abgeleitet ist (Runtime-Typen und eigene Klassen); ein String wird nicht mehr eingepackt, `throw "x"` ist ein Fehler, und `throw Exception::new("x")` ist die Schreibweise. `catch (e: Typ)` bindet `e` mit diesem Typ, fängt auch abgeleitete Typen, die erste passende Klausel gewinnt. Mit `finally`. Proposal [exceptions](../../Proposals/planned/exceptions.md), Fixture `exceptions.scs`. Offen: `throw;` zum erneuten Werfen, `catch ... when` ([catch-with-when-filter](../../Proposals/planned/catch-with-when-filter.md)) und ein `return` im `finally`-Block.
- [x] **Annotation-Klassen (G9):** `@MyAttr("x")` mit einer eigenen Klasse aus derselben Compilation funktioniert auch dann, wenn die Klasse weiter unten steht. Annotationen werden nach den Konstruktoren geschrieben. `@AttributeUsage(AttributeTargets::Class)` schreibt den Rohwert des Enum-Members. Fixture `annotation-classes.scs`, Tests `Annotation_OfAClassDeclaredLater_IsWritten` und `Annotation_WithAnEnumConstant_WritesTheRawValue`.
- [x] **`obj` als Zieltyp (G10):** `let o: obj = "a"` funktioniert. Jede Referenz (auch `string`, Klassen, Interfaces, Arrays) passt nach `obj` und behält ihren Laufzeittyp; ein Werttyp wird wie bisher geboxt. `ImplicitTypeCastTable.CanAssignTo` kennt dafür `IsReference`. Fixture `object-assignment.scs`, Tests `Object_*` in `ExtensionMethodTests`.
- [x] **Erweiterungsmethoden und LINQ (G6):** Ein `implement` auf einem Fremdtyp erzeugt Extension-Methoden, und `list.Select(...)`, `list.Sum()` und `Enumerable::Count(l)` laufen, auch auf Arrays. Generische Inferenz über `IEnumerable<T>` ist umgesetzt. Was noch fehlt, steht im Punkt „Extension-Methoden vervollständigen“ weiter unten. Umsetzung und Belege: Proposal [extension-methods](../../Proposals/planned/extension-methods.md), `ExtensionMethodTests`.
- [ ] **String-Indexer (G14):** `s[0]` meldet „Indexing requires an array or a type with an indexer“. `s.get_Chars(0)` funktioniert.
- [x] **Tupel zerlegen (G15):** `let (a, b) = f();` mit `(i32, i32)` läuft über die Extension-`Deconstruct` aus `Socordia.Base/Extensions/Tuples.scs`, für `ValueTuple` und `Tuple` mit 2 bis 7 Elementen. Tupel mit 2 bis 8 Elementen sind abgedeckt.
- [x] **Statische Felder (G16):** `static let Names: string[] = [...]` wird im statischen Konstruktor des Typs gesetzt, und der Zugriff `T::Names` liest das statische Feld ohne Instanz. Tests: `StaticField_IsReadThroughItsType`, Fixture `static-field.scs`.
- [ ] **Klasse ohne Konstruktor (G17):** `Node::new()` ohne deklarierten Konstruktor meldet „No constructor … matches“. Structs bekommen einen Standardkonstruktor, Klassen nicht.
- [ ] **`is`-Typtest und `match` (G2):** `x is string` und `match`/`switch` im Rumpf werden nicht geparst. Umsetzung nach Phase 10.
- [x] **Modulo `%` als Binäroperator:** `a % b` und `x % 2 == 0` laufen, auch in einem Lambda. `%` bleibt Postfix-Prozent (`50%`), wenn kein Wert folgt (Lookahead `IsBinaryPercent`); `CreateBinary` wählt `FRem`, `URem` oder `SRem`. Fixture `modulo.scs`. Ein eigenes `op_Modulus` auf einem Typ ist nicht geprüft.
- [x] **Shift-Operatoren `<<` und `>>`:** `a << 2` und `a >> 1` laufen für `i32`, `i64` und vorzeichenlose Typen und lassen sich mit `left_shift` und `right_shift` überladen (`BigInteger` nutzt seine eigenen). Der Lexer liest weiter zwei einzelne `<` oder `>`, damit `List<List<i32>>` schließt; `Expression.ShiftAt` fügt zwei direkt aufeinanderfolgende zusammen. Neue Rangstufe `Shift` zwischen Addition und Vergleich. Eine Zahl vor zwei `<` ist keine Einheit mehr. Fixture `shift-power-operators.scs`.
- [x] **Potenz `**`:** Auf Gleitkommazahlen ruft `**` `Math.Pow` auf und liefert `f64`. Auf `i32` und `i64` nutzt es die exakte Ganzzahl-Potenz `IntegerPower` der Runtime, behält den Typ der Basis und läuft über wie `*`; ein negativer Exponent ist ein Laufzeitfehler. Überladbar mit `power` (`op_Exponentiation`). Offen: `**` auf `u32`, `u64` und kleineren Typen. Fixture `shift-power-operators.scs`.
- [x] **`l`-Suffix und Zahlen über `i32`:** `4000000000l` und `18446744073709551615ul` laufen. `ParseNumber` hält Ziffern, die nicht in einen `i32` passen, als `ulong`, wenn direkt ein Suffix folgt, und `ApplySuffix` prüft sie gegen den Zieltyp; ohne Suffix bleibt „does not fit an i32“. Fixture `literal-suffix-wide.scs`.
- [ ] **Gemischte Operatoren für weitere Integer-Typen in `Socordia.Base`:** `Extensions/BigInteger.scs` deckt `i32` und `i64` ab. `u32`, `u64` und kleinere Typen fehlen; `u32` und `u64` hängen an der fehlenden Zero-Extension (siehe Bekannte Fehler). Danach die Operatoren für `u32` und `u64` ergänzen und die Datei aus einer Tabelle erzeugen statt von Hand, damit `i16`, `u8` usw. leicht dazukommen.
- [x] **Extension-Methoden vervollständigen:** Sichtbarkeit über `import` (ein Namespace ohne Import ist nicht sichtbar, `Socordia.Base.Extensions` ist Standard-Import), Mehrdeutigkeit als Fehler, `implement` auf Primitiven (`implement i32` über den Holder `i32Extensions`) und statische Aufrufe `Type::Name(value)`. Tests: Sichtbarkeit, Mehrdeutigkeit, Primitiv, statischer Aufruf. Generische Operatoren binden ihre Typparameter aus den Operanden. Operatoren werden über die Import-Regel gefiltert, und zwei passende Operatoren sind ein Fehler („Ambiguous operator“). Die LSP-Completion bietet die Extension-Methoden eines Fremdtyps im Repo VSCode-Extension als Member an.

Abhängigkeiten: Der Punkt „Property-Metadaten“ aus den bekannten Fehlern (Cilica) bleibt ein Tor für die Welle mit öffentlichen APIs. Die Abnahme jedes Punkts: ein Fixture unter `Fixtures/Features/`, das vorher fehlschlägt.

## Bekannte Fehler (Compiler)

Behobene Fehler stehen mit ihrer Begründung in [implemented.md](./implemented.md#compiler-fehler-behoben-aus-roadmapmd).

- [x] **Unbekannter Basisname wurde still durch `System.Object` ersetzt:** `class Derived : Open` ohne passenden
  `import` erzeugte `Derived` mit Basis `System.Object` und ohne Fehler. Ursache: Der Fehler hing am Basisnamen, und
  `Driver` sammelt Fehler nur aus dem Deklarationsbaum. Behoben, indem `ImplementInterfacesStage` den Fehler am
  Deklarationsknoten meldet (`Type 'Open' not found`). Basisklassen aus referenzierten Assemblies werden korrekt
  aufgelöst, wenn sie importiert sind und die Assembly einen eigenen Namen hat (`--root-namespace`).

- [ ] **Property ohne Metadaten-Eintrag:** Eine Property wird über ihre Accessoren (`get_X`, `set_X`) emittiert, aber nicht als Property-Zeile in den Metadaten: `Cilica.AsmIO.PropertyDef` hat nur einen internen Konstruktor, und `TypeDef` bietet keine Methode, eine Property anzulegen. Für Socordia-Code ist die Property vollständig nutzbar; ein C#- oder Reflection-Consumer sieht nur `get_X`/`set_X`. Behoben werden kann das erst mit einer öffentlichen API in Cilica.

- [ ] **Keine Zero-Extension unsignierter Ganzzahlen:** Der Emitter von Cilica kann `u8`, `u16` und `u32` nicht in einen breiteren Ganzzahltyp erweitern; der Versuch endet in „Operation is not valid due to the current state of the object“. `ImplicitTypeCastTable.CanEmitWidening` bietet diese Umwandlung deshalb gar nicht erst an: `let wide: i64 = small;` mit `small: u32` meldet „Type mismatch“, und `u8 + i16` meldet „they have no common type“. In die Fließkommatypen (`f32`, `f64`) funktioniert die Erweiterung. Behebbar erst mit einer Korrektur in Cilica.
- [ ] **Keine ausdrückliche Verengung:** Es gibt keinen Cast, der eine breite Zahl in eine schmale umwandelt. `as` wandelt Einheiten, Referenzen und Boxen um, aber keine Zahl in eine andere, und eine Umwandlungsfunktion wie `i32(x)` ist nicht umgesetzt; ein Wert, der nicht passt, ist deshalb ein Fehler ohne Ausweg.


- [x] **`return` in `try`:** behoben. `TryStatementListener` baut `try`/`catch`/`finally` mit Guards (`GuardInst`), und jeder Ausgang aus einem geschützten Bereich ist ein `leave`: `return` legt den Wert in einen Slot und springt in einen gemeinsamen Rückgabeblock, `break` und `continue` verlassen die Bereiche bis zur Schleife (`TryState.JumpTo`). Ein `finally`-Block läuft dabei vor dem Verlassen, auch bei `defer` mit vorzeitigem `return` und bei einer Ausnahme. Offen: `return` innerhalb eines `finally`-Blocks scheitert weiter an der IR-Prüfung („Block must contain a terminator“).



