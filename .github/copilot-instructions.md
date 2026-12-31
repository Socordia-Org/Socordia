# Hinweise für Beiträge (auch für KI-Agenten)

- Stelle sicher dass in Socordia.Base immer xmldoics verwendet werden wo möglich
- **Mixins mit XML-Doku:** Generierte oder geänderte Mixins in `Socordia.Base/Mixins` beschreiben Typen, Member und
  Mixin-Deklarationen mit XML-Dokumentationskommentaren (`///`) statt mit `//`. Normale `//`-Kommentare nur dort, wo
  etwas erklärungsbedürftig ist, das `///` nicht trägt.

## Ein Issue abschließen

**Pflicht:** Ein fertig implementiertes Issue immer auf GitHub schließen — mit Kommentar zur Umsetzung. Steht es in
`docs/ROADMAP.md`, den Punkt dort abhaken und den Block nach `docs/implemented.md` verschieben.

Ein Issue gilt erst als abgeschlossen, wenn alle drei Schritte zusammen erledigt sind:

1. **In der Roadmap abhaken** (`docs/ROADMAP.md`).
2. **Nach `docs/implemented.md` verschieben:** den kompletten Block aus der Roadmap entfernen und dort unter
   „Phase 4 – Umgesetzte Sprachkonstrukte" (bzw. den passenden Abschnitt) mit Beleg — Test, Datei, offene Grenzen —
   ablegen. Die Roadmap führt nur noch offene Arbeit und enthält deshalb keine `[x]`-Punkte.
3. **Das Issue auf GitHub schließen**, mit einem Kommentar, der die Umsetzung belegt (Commit, Tests, Grenzen).

Nur „Code fertig" ist nicht abgeschlossen: bleibt einer der drei Schritte offen, sind Roadmap und Issue-Tracker
widersprüchlich.

## Eine Phase abschließen

**Pflicht:** Ist eine Phase der Roadmap umgesetzt, sofort committen, bevor die nächste Arbeit beginnt. Die Änderungen
der Phase (Code, Tests, `docs/ROADMAP.md`, `docs/implemented.md`) gehören in einen Commit, nicht auf mehrere verteilt
und nicht über Phasen hinweg vermischt.

## C#-Stil

- **Jede Klasse in eine eigene Datei.** Jede Klasse und jeder eigene Typ (auch `record`, `struct`, `enum`)
  bekommt eine eigene `.cs`-Datei mit passendem Namen; keine Sammeldateien mit mehreren Typen.
- **Immer Collection-Expressions statt `ToArray()`.** `x.ToArray()` wird zu `[.. x]`, `seq.Select(f).ToArray()`
  zu `[.. seq.Select(f)]`. Gilt auch für `ToList()` und `new T[] { ... }`.
  - Fehlt der Zieltyp (`var`), den Typ hinschreiben: `Value[] args = [.. ...];`.
  - `Container<T>` aus OmniSharp kennt kein `Add`; dort den Konstruktor mit Collection-Expression füllen:
    `new Container<T>([.. ...])`.
- Als Stilregel hinterlegt in `src/.editorconfig` (`dotnet_style_prefer_collection_expression`).

## Sprache Socordia

- **Completion mitdenken:** Wird ein neues Sprachfeature implementiert (Syntax, Schlüsselwort, Deklaration,
  Typform), prüfen, ob die Completion im LSP (`VSCode-Extension/LSP`) erweitert werden muss: passt der neue Kontext
  in den `CaretContextResolver`, werden die richtigen Elemente vorgeschlagen und gefiltert?
- **Semantikmodell mitdenken:** Wird ein neues Sprachfeature eingeführt (Syntax, Schlüsselwort, Deklaration,
  Typform, Operator, Konvertierung), prüfen, ob auch das gemeinsame Semantikmodell (`Socordia.Semantics`) angepasst
  werden muss — etwa für Bindung, Typauflösung, Überladungsauswahl, Symbole oder Modellabfragen des LSP.
- **Begriff: Attribute heißen in Socordia *Attribute*.** In Code, Tests, AST und Doku wird der Begriff
  „Attribute" verwendet.
  - Syntax: `@Name` bzw. `@Name(argumente)`, zum Beispiel `@Serializable`. **Nicht** die C#-Form `[Name]`.
  - AST-Knoten: `Attribute` (`Socordia.CodeAnalysis/AST/Attribute.cs`); die Parser-Regel ist `AttributeParser`.
  - In den Metadaten der Ausgabe landet daraus das .NET-Attribut `<Name>Attribute` (`@Serializable` →
    `SerializableAttribute`).
- **Sprachversion mitführen:** Jedes Sprachfeature hat eine Mindestversion (`LanguageFeatures` in
  `SocordiaC/Compilation`). Wird ein Feature umgesetzt, wird es dort mit der Stufe eingetragen, die `docs/ROADMAP.md`
  für es vorsieht; ist es noch in Arbeit, mit `Experimental` markieren. Wird ein Feature geplant, nennt der Abschnitt
  in der Roadmap die Sprachstufe direkt, etwa „Sprachstufe: 2".
- **Proposal-Status nach vollständiger Umsetzung:** Ist ein Sprachfeature vollständig implementiert (Compiler,
  Semantik, LSP, Tests), wird das zugehörige Proposal im Ordner der Sprachversion (zum Beispiel `Proposals/1.0/`)
  auf `Status: Implemented` gesetzt — nicht auf `Accepted`. `Accepted` bleibt für beschlossene, noch nicht
  vollständig umgesetzte Features und für `experimental/`.
- Lokale Variablen beginnen mit `let`, nicht mit `var`.
- Die aktuelle Instanz heißt `self` (wie `this` in C#); ein Parameter verdeckt ein gleichnamiges Feld des Typs.
- Ein Programm nutzt die freien Funktionen einer Bibliothek über `--reference-namespace <NS>`; der
  Assembly-Name der Ausgabe ist der `--root-namespace` (sonst `Socordia.Output`).
- **Sprachwissen aus Qdrant:** Informationen über die Sprache Socordia (Syntax, Schlüsselwörter, Semantik, Build,
  Tooling, Diagnosecodes, Projektregeln) stammen aus dem Qdrant-Store (Collection `socordia`). Dort zuerst suchen,
  bevor Annahmen getroffen werden. Die Einträge mit „KORREKTUR“ oder „verifiziert“ haben Vorrang vor älteren.
  Stimmt ein Eintrag nicht mit dem Code überein, ist der Code maßgeblich; der Eintrag wird dann aktualisiert.
- **Qdrant bei Sprachänderungen aktualisieren:** Wird ein neues Sprachfeature implementiert oder die Sprache
  geändert (Syntax, Schlüsselwort, Semantik, Typform, Diagnose, Build- oder Tooling-Verhalten), wird der Qdrant-Store
  im selben Zug aktualisiert: betroffene Einträge korrigieren oder einen neuen Eintrag anlegen, mit Verweis auf
  Datei und Test.
