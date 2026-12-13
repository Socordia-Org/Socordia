# Socordia – Roadmap Makrosystem

Stand: 2026-12-13 · Grundlage: Analyse von `Socordia.CodeAnalysis/Macros`, `SocordiaC/Stages/MacroExpansionStage.cs`, `SocordiaC/Compilation/Listeners/Body/TypedMacroListener.cs`, `SocordiaC/Compilation/Utils.Values.cs` und `Socordia.Base/Macros/System.scs`.

Ergänzt [Phase 11 – Macros](./ROADMAP.md#phase-11--macros-geplant) der Hauptroadmap. Dort stehen die geplanten Makros, hier geht es um Korrektheit, Struktur und Performance des Makrosystems selbst.

**Priorität:**
- **P0:** erzeugt falschen Code oder verschluckt Fehler. Sofort beheben.
- **P1:** Semantik- oder Designfehler, die Nutzer treffen. Als Nächstes.
- **P2:** Struktur und Performance. Wenn P0 und P1 erledigt sind.
- **P3:** Aufräumen und Komfort.

Die Phasen bauen aufeinander auf. Innerhalb einer Phase ist die Reihenfolge die empfohlene Umsetzungsreihenfolge.

---

## Phase M4 – Performance (P2)

Vorher einen Benchmark anlegen (z. B. 1 000 Aufrufe von `swap`, `repeat` und `with_lock`), damit sich die Verbesserungen messen lassen.

- [x] **M4.1 Klonen statt neu parsen.** Pro Aufruf wird das Template geparst, dazu jede Verwendung jedes Arguments und der Block. Der Parser hat die Argumente in `ParseMacroCall` bereits geparst, das Ergebnis wird verworfen.
  - Umsetzung: Eine `DeepClone()` für `AstNode`. Das Template wird einmal pro Makro geparst und gecacht, Argumente und Block werden für jede Verwendung geklont. Das löst auch das Problem mit zwei Eltern pro Knoten, wegen dem neu geparst wird.
  - Abhängig von M1.2 (gemeinsame Hilfsmethode fürs Parsen).
- [x] **M4.2 Makro-Metadaten cachen.** `IsTyped`, die Parameterliste, `expectsBlock` und das Quote-Template werden bei jedem Aufruf neu berechnet. Einmal in `Collect` als `MacroInfo` ablegen.
- [x] **M4.3 Durchläufe pro Knoten verringern.** `MoveDeferredToEnd` und `WarnDeprecatedCalls` laufen über jeden Knoten und bauen jeweils eine Liste. Nur bei Blöcken ausführen bzw. nur, wenn `_deferred` oder `_deprecated` nicht leer ist (entfällt teilweise durch M1.4 und M2.2).
- [x] **M4.4 `TypedMacroListener` ohne Listenkopie.** `parent.Children.ToList().IndexOf(node)` durch einen direkten Index ersetzen.
- [ ] **M4.5 (zurückgestellt: nur enum_to_string und memoize parsen noch, und dort erzeugt der Text eine Funktion; geringer Nutzen) Einfache eingebaute Makros direkt als AST.** `nameof` und `enum_to_string` bauen ihre Knoten direkt, statt einen Wrapper-Quelltext zu parsen.

## Abhängigkeiten

| Punkt | Hängt ab von |
|-------|--------------|
| M3.4  | M2.7 |
| M4.1  | M1.2 |
| M4.3  | M1.4, M2.2 |
| M5.3  | M3.1 |
| M1.4  | – (ersetzt das Verschieben in `MoveDeferredToEnd`) |

## Offen (noch nicht entschieden)

- Ob L-Wert-Parameter (`swap`) eine eigene Parameterart bekommen (M1.3).
- Ob ein lokales Makro ein gleichnamiges Bibliotheksmakro überschreiben darf oder ob das ein Fehler ist (M2.4).
- Ob die deklarierten Parametertypen geprüft werden oder nur `expr`, `name`, `type` und `block` zulässig sind (M3.4).
