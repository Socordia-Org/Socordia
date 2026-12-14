# ADR 0005: Zusammengesetzte Units aus einer Multiplikation

- **Status:** Angenommen
- **Datum:** 2026-12-14
- **Bezug:** ADR 0003 (Unit-Konvertierungsregeln), ADR 0004 (Präfix-Automatik), Phase 6 ([ROADMAP.md](../ROADMAP.md))

## Kontext

`12<m*m>` und `unit km/h` waren schon möglich: `ParsingUtils.CompositeUnitName` baut aus den Teilen einen Namen
(`M_Times_M`, `Km_Per_H`), und `CompositeUnitCollector` legt für jeden so benannten Typ eine Deklaration mit `f64` an.
Eine Operation zweier Units war dagegen ein Fehler — `a * b` meldete „Cannot multiply two units … the result unit is
not defined“. Damit ließ sich eine Fläche aus zwei Längen nur über ein Literal bilden, nicht aus Variablen.

## Entscheidungen

1. **`unit * unit` ergibt die zusammengesetzte Unit.** Der Typ heißt wie beim Literal: `m * m` ist `M_Times_M`, also
   derselbe Typ, den `12<m*m>` und `unit m*m` bezeichnen. Produkt und deklarierter Typ sind damit ein Typ, nicht zwei.
2. **Der Name entsteht aus den geschriebenen Unit-Namen**, nicht aus den Typnamen: `m * kW` ist `M_Times_KW` und
   entspricht `12<m*kW>`. Die geschriebenen Namen stehen im `Name`-Feld des Unit-Typs (`UnitTypeFactory`), das
   Prefix- und Deklarationspfad gemeinsam setzen.
3. **Kein Vereinfachen.** `m * m` wird nicht zu `m²`, `m * cm` wird nicht umgerechnet, sondern `M_Times_Cm`. Eine
   automatische Vereinfachung bräuchte Fachwissen über Produkte und wäre nicht mehr aus den Namen ablesbar.
4. **Der Rohwert wird multipliziert.** Beide Operanden liefern ihren `value__`, das Produkt wird in den neuen Typ
   verpackt. Der Typ ist mit `f64` hinterlegt (`CompositeUnitCollector.RawType`), ein Operand mit anderem Rohwert wird
   vorher konvertiert.
5. **Der Typ wird bei Bedarf angelegt.** Ein Produkt, das kein Quelltext nennt (`a * b` ohne `unit m*m` in einer
   Signatur), erzeugt seinen Typ beim Kompilieren des Körpers. Das ist hier unbedenklich: der Name folgt allein aus den
   beiden Operanden, und der zweite Aufruf findet den Typ über `FindType`. Anders als bei der Präfix-Automatik
   (ADR 0004) hängt kein Ergebnis von der Reihenfolge der Bodies ab.
6. **Division bleibt offen.** `a / b` bildet weiterhin keinen `_Per_`-Typ. Der Parser kennt `km/h` als Schreibweise,
   die Semantik einer Division zweier Units (Kürzen, Umrechnen) ist aber nicht entschieden.

## Folgen

- **Grenzen:** Das Produkt hat keine Regeln. `M_Times_M` konvertiert in keine andere Unit, solange niemand ein
  `rules for` dafür schreibt. Insbesondere ist `1<m*m> + 1<cm²>` ein Fehler, obwohl beide eine Fläche meinen: die Namen
  sind verschieden und es gibt keine Regel zwischen ihnen.
- **Zuweisung:** `let a: unit m*m = x * y;` funktioniert, weil beide Seiten denselben Typ nennen.
- **Tests:** `FeatureTests.MultiplyingTwoUnits_ComposesTheResultType` (Fixture `Fixtures/Features/unit-multiply.scs`)
  prüft `2<m> * 3<m> = 6 M_Times_M`, `2<m> * 5<s> = 10 M_Times_S` und dass `unit m*m` in der Signatur derselbe Typ ist.
  Der frühere Fehlerfall (`Errors/unit-multiply-units.scs`) ist entfernt.
