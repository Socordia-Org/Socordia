# ADR 0005: Zusammengesetzte Units aus einer Multiplikation

- **Status:** Angenommen
- **Datum:** 2026-12-14
- **Bezug:** ADR 0003 (Unit-Konvertierungsregeln), ADR 0004 (Präfix-Automatik), Phase 6 ([ROADMAP.md](../ROADMAP.md))

## Kontext

`12<m*m>` und `unit km/h` waren schon möglich: `ParsingUtils.CompositeUnitName` baut aus den Teilen einen Namen, und
`CompositeUnitCollector` legt für jeden so benannten Typ eine Deklaration mit `f64` an. Eine Operation zweier Units war
dagegen ein Fehler — `a * b` meldete „Cannot multiply two units … the result unit is not defined“. Damit ließ sich eine
Fläche aus zwei Längen nur über ein Literal bilden, nicht aus Variablen.

## Entscheidungen

1. **`unit * unit` ergibt die zusammengesetzte Unit.** Der Typ heißt wie beim Literal: `m * m` ist `M2`, also derselbe
   Typ, den `unit m²` und `12<m*m>` bezeichnen. Produkt und deklarierter Typ sind damit ein Typ, nicht zwei.
2. **Der Name entsteht aus den geschriebenen Unit-Namen**, nicht aus den Typnamen: `m * kW` ist `M_Times_KW` und
   entspricht `12<m*kW>`. Die geschriebenen Namen stehen im `Name`-Feld des Unit-Typs (`UnitTypeFactory`), das
   Prefix- und Deklarationspfad gemeinsam setzen.
3. **Gleiche Namen falten ihre Potenz.** `m * m` ist `m²` (`M2`), `m² * m` ist `m³` (`M3`), `m² * m²` ist `m4` (`M4`).
   Die Faltung liegt in `ParsingUtils.CompositeUnitName`, gilt also auch für die geschriebene Form `unit m*m`. Dadurch
   trifft ein Produkt aus `cm * cm` die in der Bibliothek deklarierte `cm²` samt ihren Regeln.
4. **Verschiedene Units werden nicht umgerechnet.** `m * cm` ist `M_Times_Cm` und nicht ein konvertierter Meter; die
   Teile bleiben in der Reihenfolge, in der sie geschrieben sind (`kg*m*s` ist `Kg_Times_M_Times_S`). Eine Umrechnung
   vor dem Multiplizieren bräuchte Fachwissen über Produkte und wäre aus dem Namen nicht mehr ablesbar.
5. **Der Rohwert wird multipliziert.** Beide Operanden liefern ihren `value__`, das Produkt wird in den neuen Typ
   verpackt. Der Typ ist mit `f64` hinterlegt (`CompositeUnitCollector.RawType`), ein Operand mit anderem Rohwert wird
   vorher konvertiert.
6. **Der Typ wird bei Bedarf angelegt.** Ein Produkt, das kein Quelltext nennt (`a * b` ohne `unit m*m` in einer
   Signatur), erzeugt seinen Typ beim Kompilieren des Körpers. Das ist hier unbedenklich: der Name folgt allein aus den
   beiden Operanden, und der zweite Aufruf findet den Typ über `FindType`. Anders als bei der Präfix-Automatik
   (ADR 0004) hängt kein Ergebnis von der Reihenfolge der Bodies ab.
7. **Ein vorhandener Typ wird wiederverwendet.** `Compose` sucht den Namen im Modul und in den Referenzen, bevor es
   einen Typ anlegt. `cm * cm` ergibt deshalb die `cm²` der Bibliothek und nicht eine lokale Kopie.
8. **Die Division bleibt offen.** `a / b` bildet weiterhin keinen `_Per_`-Typ. Der Parser kennt `km/h` als Schreibweise,
   die Semantik einer Division zweier Units (Kürzen, Umrechnen) ist aber nicht entschieden.

## Folgen

- **Regeln:** Ein Produkt hat nur dann Regeln, wenn die Unit deklariert ist. `m * m` ist `m²` — für die Bibliothek
  bringt `cm² ↔ m²` eine Regel mit; `m * cm` ist dagegen `M_Times_Cm` ohne Regel, und `1<m*cm> + 1<cm²>` bleibt ein
  Fehler.
- **Zuweisung:** `let a: unit m*m = x * y;` funktioniert, weil beide Seiten denselben Typ nennen.
- **Schreibweise:** `unit m*m`, `unit m²`, `12<m*m>` und `12<m²>` bezeichnen alle `M2`. Die Hochzahl selbst ist nur
  eine Lesart; der Compiler speichert den Namen mit der Ziffer (`m2`).
- **Tests:** `FeatureTests.MultiplyingTwoUnits_ComposesTheResultType` (Fixture `Fixtures/Features/unit-multiply.scs`)
  prüft `2<m> * 3<m> = 6 M2`, dass `unit m*m` und `unit m²` in den Signaturen derselbe Typ `M2` sind, und
  `2<m> * 5<s> = 10 M_Times_S`. `DefaultImportTests.BaseSquare_FromAProduct_IsTheDeclaredSquare` belegt über die
  geladene Bibliothek, dass `2<cm> * 2<cm>` die deklarierte `cm²` ist: `4 cm² = 0.0004 m²`. Der frühere Fehlerfall
  (`Errors/unit-multiply-units.scs`) ist entfernt.