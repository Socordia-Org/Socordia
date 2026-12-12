# ADR 0003: Konvertierungsregeln für Unit-of-Measure-Typen

- **Status:** Angenommen (Entscheidungen 1, 2 und 4 vom Nutzer bestätigt; Entscheidung 3 und Folge 5 vom Nutzer gelockert, siehe unten; Folge 6 abgeleitet, zur Bestätigung)
- **Datum:** 2026-12-11

## Kontext

Units sind heute `Measure`-Typen um einen Zahlenwert (`CollectUnitsListener`). Es gibt keine Möglichkeit, festzulegen, wie eine Unit in eine andere umgerechnet wird. Issues #197 und #218 verlangen funktionierende Unit-of-Measure-Typen. Ohne Konvertierungsregeln wären Ausdrücke wie `1 cm + 1 m` entweder ein stiller Fehler oder ungültig, ohne dass der Nutzer es steuern kann.

## Entscheidungen

1. **Fehlende Regel ist ein Typfehler.** Wechselt ein Ausdruck oder eine Zuweisung die Unit und gibt es keine Regel, meldet der Compiler einen Fehler mit Position. Es gibt keine stille Umwandlung.
2. **Regeln sind transitiv.** Gibt es `cm → m` und `m → km`, dann gilt auch `cm → km`. Der Compiler setzt Regeln entlang eines Pfades zusammen.
3. **Regeln sind umkehrbar, sofern eine Umkehrung angegeben ist.** Eine Regel `a → b` kann zusammen mit ihrer Umkehrung `b → a` angegeben werden. Die Umkehrung wird nicht geraten. Ohne Umkehrung ist die Regel nur einseitig gültig (Nutzerentscheidung: `one_way` statt Fehler).
4. **Beliebige Funktionen.** Eine Regel ist keine Konstante, sondern eine Funktion von Wert zu Wert. Lineare Faktoren sind nur ein Spezialfall.

## Folgen (abgeleitet, zur Bestätigung)

5. **Umkehrung wird explizit angegeben.** Eine beliebige Funktion lässt sich nicht automatisch umkehren. Die Umkehrung ist deshalb ein eigenes Element der Regel. Fehlt sie, ist die Regel einseitig und die Gegenrichtung nicht verfügbar. Diese Folge wurde durch die Entscheidung `one_way` gelockert.

### Regelsyntax (Entwurf)

Die Richtung wird über zwei neue Schlüsselwörter `to` und `from` angegeben. Der Block steht unter `rules for <Ziel-Unit>`, der Stil folgt `func`:

```
unit cm
unit m

rules for m {
    // m -> cm: Hinrichtung. Die Parameter- und Rückgabetypen sind Units und brauchen `unit`.
    to cm(x: unit m): unit cm { return x * 100; }
    // cm -> m: Rückrichtung (optional)
    from cm(x: unit cm): unit m { return x / 100; }
}
```

- Der Parameter ist die Quell-Unit, der Rückgabetyp die Ziel-Unit. Der Name nach `to` oder `from` beschreibt nur die Richtung.
- Der Compiler erzeugt für jede Regel eine Methode `ConvertTo<Ziel>`, benannt nach der Rückgabe-Unit. Eine `to`- und eine `from`-Regel kollidieren dadurch nicht.
- Das Ergebnis einer Regel wird in die Ziel-Unit umverpackt. Der Regelkörper darf also den Rohwert der Quell-Unit skalieren; der Compiler macht daraus die Ziel-Unit.
- Transitivität braucht keine eigene Angabe: Der Compiler setzt Regeln über Pfade zusammen.
- `to` und `from` sind neue Schlüsselwörter. Die Syntax ist ein Entwurf und wird vor der Umsetzung noch geprüft.
6. **Mehrdeutige Pfade sind ein Fehler.** Gibt es zwischen zwei Units mehrere Wege, die verschiedene Ergebnisse liefern, meldet der Compiler einen Fehler. Eine stille Wahl des „ersten“ Pfades wäre ein versteckter Fehler. Zyklen werden beim Zusammensetzen erkannt und ebenfalls als Fehler gemeldet.

## Konsequenzen

- Die Regelsyntax muss Hin- und Rückfunktion aufnehmen. Ob `rules for` wiederverwendbar ist, wird bei der Umsetzung geprüft.
- Der Codegen muss Funktionsaufrufe für Umrechnungen einfügen, nicht nur Konstanten. Das ist aufwendiger als ein Faktor.
- Die Dokumentation (Sprachreferenz, Fixtures) muss Regeln, Umkehrung und die Fehlerfälle beschreiben.
- Die Fixture-Pflicht gilt: je ein Positivfall, ein Fall mit fehlender Regel, ein Fall mit fehlender Umkehrung und ein mehrdeutiger Pfad.

## Vordefinierte Einheiten

Die Standardbibliothek (Roadmap Phase 7) liefert Einheiten und ihre Umrechnungen fertig aus. Sie nutzt dasselbe Regelmodell wie Nutzercode, also `rules for`-Blöcke mit `to` und `from`. Es gibt keine Sonderregeln für die Standardbibliothek.

### Computer-Einheiten

- **Binär und dezimal sind getrennte Familien.** `KiB` (1024 B) und `kB` (1000 B) sind verschiedene Units. Es gibt keine implizite Umrechnung zwischen ihnen, außer über eine explizite Regel mit Faktor.
- **Pixel braucht einen Kontext.** `px` ist keine feste Länge. Die Umrechnung zu physikalischen Längen ist eine Funktion mit Pixeldichte als Parameter. Kein stiller Standardwert (z. B. 96 dpi). Entschieden: Jede Pixel-Umrechnung verlangt die dpi explizit.

## Zusammengesetzte Units

Units lassen sich aus anderen Units zusammensetzen, mit `/` (Division) und `*` (Multiplikation):

```
let x : unit km/h = 12<km/h>;
let y : unit kg*m = 3<kg*m>;
```

- Typ und Literal lesen denselben Ausdruck (`UnitExpressionParser`) und erzeugen denselben Namen. Dadurch findet die Regelsuche den Typ immer.
- Der Name ist ein gültiger Bezeichner: `/` wird zu `_Per_`, `*` zu `_Times_`. Also `km/h` → `Km_Per_H`, `kg*m` → `Kg_Times_M`. Die Namensbildung liegt zentral in `ParsingUtils.CompositeUnitName`.
- Ein zusammengesetzter Typ ist eine eigene Unit mit eigenem Rohwert. Er ist nicht automatisch gleich seinen Bestandteilen, `km/h` braucht also Regeln, um in `km` oder `h` umgerechnet zu werden.
- Status: Parser und Namensbildung sind umgesetzt. Die Abdeckung durch Tests und die Codegenerierung für zusammengesetzte Typen sind noch zu prüfen.

## Offene Punkte

- Genaue Syntax der Regeln (Funktionsform und Paarung von Hin- und Rückrichtung).
- Genauigkeit der Werte (`double` oder `decimal`, Issue #220).
- Wie Zyklen fachlich behandelt werden, falls eine Regel nur numerisch gleich ist (z. B. Rundung).
