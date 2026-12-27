# Socordia – Roadmap

Stand: 2026-12-27 · Quelle: Issues von [Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia) (5 offen), den Projektdateien der geklonten Repos und der SDK-Analyse.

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

- Abgleich mit C#-Union-Metadaten (Attribute, Signaturen) als Testgruppe (offener Teil aus #198)
- Hinweis: Die C#-`case`-Syntax ist im .NET-11-SDK noch nicht verfügbar. Socordia behält seine eigene Syntax (`type X = | Name(feld: typ)`).

### 4.3 Infrastruktur und Tooling

- [ ] #215 Compiler debugging options

## Hinweise

- Abgehakte Punkte stehen in [implemented.md](./implemented.md); diese Datei führt nur noch die offenen.
- Die Issue-Zusammenfassung stammt von den Titeln. Die Beschreibungen wurden nicht einzeln gelesen.

## Phase 11 – Macros (geplant)

Sprachstufe: 2 für die bestehenden Makros.

Die vorhandenen Makros sind in [implemented.md](./implemented.md#standardmakros-und-zerlegung-phase-11) dokumentiert.

### Learn-Tutorial: XML-Bäume mit `#xml` bauen (geplant)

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

### `#xml` und `#json` in `Socordia.Base` (geplant)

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

### `#grammar` für kleine Parser (geplant)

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
- Nullable Referenztypen (`T?`) und **`notnull`-Durchsetzung**: `notnull` wird derzeit nur als
  `NullableAttribute`-Metadatum emittiert; Typargumente und Zuweisungen werden noch nicht gegen Nullbarkeit geprüft.
  Geplant sind nullable Typangaben mit Flussanalyse, Null-Operatoren (`??`, `??=`) und die Ablehnung
  von Nullable-Referenztypen als Typargument für `notnull`-Constraints.
- Records und `with`-Ausdrücke; die bereits unterstützten Primärkonstruktoren dafür wiederverwenden.
- `using`-Deklaration ohne Block für `IDisposable`.
- Index vom Ende (`^1`) und Bereichszugriff auf Sequenzen; bestehende Range-Werte und `for`-Ranges unverändert lassen.
- Generische Unions (`union Option<T>(...)`). Enums sind bewusst nicht generisch.
- Default-Methoden in Interfaces.
- Attributeen: Unterstützung für nichtliterale konstante Argumente erweitern (beispielsweise Enum-Werte).
- Benannte Tuple-Elemente (`(x: 1, y: 2)`).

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
  `Option<T>` festlegen.
- Hilfstypen für `async`/`await` (Phase 9) und String-Interpolation.
- Attribute/Templates konsolidieren, API-Doku und Tests.

Abhängigkeit: Phase 9/12 bei Bedarf; sonst unabhängig.

## Phase 30 – Socordia.Base ausbauen (geplant)

Ziel: Die Standardbibliothek über die vorhandenen Mixins hinaus erweitern.

- Offen: JSON-APIs, Datei-I/O und Assertions für Tests; weitere Mixins nach dem Muster `Socordia.Base/Mixins/*.scs`.
- Opt-in DSL-Makros `#xml`, `#json` und `#grammar` nach Phase 11 bereitstellen.
- Bibliotheksgrenze mitprüfen: Makros reisen über `MacroLibAttribute`, Mixins über das Template in `Describe()` und Units über `MeasureAttribute`; Tests über eine Assembly-Grenze.

Abhängigkeit: Phase 12/29 bei Sprachbezug.

## Phase 38 – Blocker für die Selbstübersetzung (geplant)

Ziel: Die Lücken schließen, die beim Portieren des Compilers in Socordia auftreten. Quelle: [bootstrap-plan.md](./bootstrap-plan.md), Abschnitt 3. Die Punkte stammen aus Probeläufen mit dem gebauten `scc`. Die Reihenfolge folgt der Welle 1 des Plans.

- [ ] **`??` und `T?` (G5):** `a ?? b` und `string?` werden nicht geparst. Entscheidung mit den Proposals `none-operator` und `postfix-unpack-and-null-conditional`.
- [ ] **String-Indexer (G14):** `s[0]` meldet „Indexing requires an array or a type with an indexer“. `s.get_Chars(0)` funktioniert.
- [ ] **Klasse ohne Konstruktor (G17):** `Node::new()` ohne deklarierten Konstruktor meldet „No constructor … matches“. Structs bekommen einen Standardkonstruktor, Klassen nicht.
- [ ] **Gemischte Operatoren für weitere Integer-Typen in `Socordia.Base`:** `Extensions/BigInteger.scs` deckt `i32` und `i64` ab. `u32`, `u64` und kleinere Typen fehlen; `u32` und `u64` hängen an der fehlenden Zero-Extension (siehe Bekannte Fehler). Danach die Operatoren für `u32` und `u64` ergänzen und die Datei aus einer Tabelle erzeugen statt von Hand, damit `i16`, `u8` usw. leicht dazukommen.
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

- [ ] **Hygiene jenseits von `$gensym`:** Generierte lokale Namen und Parameter kollisionsfrei machen, ohne dass der Mixin-Autor jedes `$gensym` von Hand setzt.

**Phase 4 – Tooling**

- [ ] **Test-/Template-Debugging:** Ein Mittel, um die Expansion eines Mixins nachzuvollziehen (Rule-Auswahl, Loops, Platzhalter). Ein Template-Debugger existiert noch nicht (`mixins.md`, Limits); er baut auf Rule-Auswahl, Member-Loops und Expansion auf.

Abhängigkeiten: Die statischen Loops und statischen Member (Phase 2) bauen auf den vorhandenen Member-Loops und der Template-Expansion auf; Template-Debugging (Phase 4) baut auf Rule-Auswahl, Member-Loops und Expansion auf; die Hygiene (Phase 3) ist unabhängig und kann später priorisiert werden. Empfohlene Reihenfolge: Phase 2, dann Phase 3, dann Phase 4.

Nicht eingeplant: Mixin-Komposition/Overrides, konditionale Includes und Modifier/Sichtbarkeit (nicht ausgewählt) sowie Mixins auf Records. Records als Deklaration plant Phase 12; record-spezifisches Mixin-Verhalten ist laut `mixins.md` (Limits) nicht geplant, und der Standardmixin `Record` deckt Typen ab, die ihn einbinden.

## Bekannte Fehler (Compiler)

Behobene Fehler stehen mit ihrer Begründung in [implemented.md](./implemented.md#compiler-fehler-behoben-aus-roadmapmd).

- [ ] **Property ohne Metadaten-Eintrag:** Eine Property wird über ihre Accessoren (`get_X`, `set_X`) emittiert, aber nicht als Property-Zeile in den Metadaten: `Cilica.AsmIO.PropertyDef` hat nur einen internen Konstruktor, und `TypeDef` bietet keine Methode, eine Property anzulegen. Für Socordia-Code ist die Property vollständig nutzbar; ein C#- oder Reflection-Consumer sieht nur `get_X`/`set_X`. Behoben werden kann das erst mit einer öffentlichen API in Cilica.

- [ ] **Keine Zero-Extension unsignierter Ganzzahlen:** Der Emitter von Cilica kann `u8`, `u16` und `u32` nicht in einen breiteren Ganzzahltyp erweitern; der Versuch endet in „Operation is not valid due to the current state of the object“. `ImplicitTypeCastTable.CanEmitWidening` bietet diese Umwandlung deshalb gar nicht erst an: `let wide: i64 = small;` mit `small: u32` meldet „Type mismatch“, und `u8 + i16` meldet „they have no common type“. In die Fließkommatypen (`f32`, `f64`) funktioniert die Erweiterung. Behebbar erst mit einer Korrektur in Cilica.
- [ ] **Keine ausdrückliche Verengung:** Es gibt keinen Cast, der eine breite Zahl in eine schmale umwandelt. `as` wandelt Einheiten, Referenzen und Boxen um, aber keine Zahl in eine andere, und eine Umwandlungsfunktion wie `i32(x)` ist nicht umgesetzt; ein Wert, der nicht passt, ist deshalb ein Fehler ohne Ausweg.

- [ ] **`return` in `finally`:** Scheitert weiter an der IR-Prüfung („Block must contain a terminator“).



