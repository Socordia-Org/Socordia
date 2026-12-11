# ADR 0003: Konvertierungsregeln für Unit-of-Measure-Typen

- **Status:** Angenommen (Entscheidungen 1 bis 4 vom Nutzer bestätigt; Folgen 5 bis 6 abgeleitet, zur Bestätigung)
- **Datum:** 2026-12-11

## Kontext

Units sind heute `Measure`-Typen um einen Zahlenwert (`CollectUnitsListener`). Es gibt keine Möglichkeit, festzulegen, wie eine Unit in eine andere umgerechnet wird. Issues #197 und #218 verlangen funktionierende Unit-of-Measure-Typen. Ohne Konvertierungsregeln wären Ausdrücke wie `1 cm + 1 m` entweder ein stiller Fehler oder ungültig, ohne dass der Nutzer es steuern kann.

## Entscheidungen

1. **Fehlende Regel ist ein Typfehler.** Wechselt ein Ausdruck oder eine Zuweisung die Unit und gibt es keine Regel, meldet der Compiler einen Fehler mit Position. Es gibt keine stille Umwandlung.
2. **Regeln sind transitiv.** Gibt es `cm → m` und `m → km`, dann gilt auch `cm → km`. Der Compiler setzt Regeln entlang eines Pfades zusammen.
3. **Regeln sind umkehrbar.** Eine Regel `a → b` ist immer zusammen mit ihrer Umkehrung `b → a` gültig. Die Umkehrung wird nicht geraten, sondern gilt als Teil der Regel.
4. **Beliebige Funktionen.** Eine Regel ist keine Konstante, sondern eine Funktion von Wert zu Wert. Lineare Faktoren sind nur ein Spezialfall.

## Folgen (abgeleitet, zur Bestätigung)

5. **Umkehrung wird explizit angegeben.** Eine beliebige Funktion lässt sich nicht automatisch umkehren. Deshalb muss jede Regel beide Richtungen liefern, zum Beispiel als Paar aus Hin- und Rückfunktion. Eine Regel ohne Umkehrung ist ein Fehler. Das ist die Konsequenz aus Entscheidung 3 und 4.
6. **Mehrdeutige Pfade sind ein Fehler.** Gibt es zwischen zwei Units mehrere Wege, die verschiedene Ergebnisse liefern, meldet der Compiler einen Fehler. Eine stille Wahl des „ersten“ Pfades wäre ein versteckter Fehler. Zyklen werden beim Zusammensetzen erkannt und ebenfalls als Fehler gemeldet.

## Konsequenzen

- Die Regelsyntax muss Hin- und Rückfunktion aufnehmen. Ob `rules for` wiederverwendbar ist, wird bei der Umsetzung geprüft.
- Der Codegen muss Funktionsaufrufe für Umrechnungen einfügen, nicht nur Konstanten. Das ist aufwendiger als ein Faktor.
- Die Dokumentation (Sprachreferenz, Fixtures) muss Regeln, Umkehrung und die Fehlerfälle beschreiben.
- Die Fixture-Pflicht gilt: je ein Positivfall, ein Fall mit fehlender Regel, ein Fall mit fehlender Umkehrung und ein mehrdeutiger Pfad.

## Offene Punkte

- Genaue Syntax der Regeln (Funktionsform und Paarung von Hin- und Rückrichtung).
- Genauigkeit der Werte (`double` oder `decimal`, Issue #220).
- Wie Zyklen fachlich behandelt werden, falls eine Regel nur numerisch gleich ist (z. B. Rundung).
