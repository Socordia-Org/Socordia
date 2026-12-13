# Socordia â€“ Roadmap Makrosystem

Stand: 2026-12-13 Â· Grundlage: Analyse von `Socordia.CodeAnalysis/Macros`, `SocordiaC/Stages/MacroExpansionStage.cs`, `SocordiaC/Compilation/Listeners/Body/TypedMacroListener.cs`, `SocordiaC/Compilation/Utils.Values.cs` und `Socordia.Base/Macros/System.scs`.

ErgÃ¤nzt [Phase 11 â€“ Macros](./ROADMAP.md#phase-11--macros-geplant) der Hauptroadmap. Dort stehen die geplanten Makros, hier geht es um Korrektheit, Struktur und Performance des Makrosystems selbst.

**PrioritÃ¤t:**
- **P0:** erzeugt falschen Code oder verschluckt Fehler. Sofort beheben.
- **P1:** Semantik- oder Designfehler, die Nutzer treffen. Als NÃ¤chstes.
- **P2:** Struktur und Performance. Wenn P0 und P1 erledigt sind.
- **P3:** AufrÃ¤umen und Komfort.

Die Phasen bauen aufeinander auf. Innerhalb einer Phase ist die Reihenfolge die empfohlene Umsetzungsreihenfolge.

---

## Phase M1 â€“ Falscher Code und verschluckte Fehler (P0)

- [x] **M1.1 `memoize` befÃ¼llt den Cache nie.** `ExpandMemoize` fÃ¼gt nur den Lookup ein. AuÃŸerdem wird der Cache mit `= 0` statt mit einem neuen `Dictionary` initialisiert.
  - Umsetzung: Jedes `return x;` im FunktionskÃ¶rper durch `let __r = x; cache[p] = __r; return __r;` ersetzen. Den Cache mit `new Dictionary<K, V>()` initialisieren.
  - Test: Eine Funktion mit ZÃ¤hler wird zweimal mit demselben Argument aufgerufen, der KÃ¶rper lÃ¤uft nur einmal.
- [x] **M1.2 Fehler beim Parsen von Templates und Argumenten weitergeben.** `ParseTemplate`, `ParseExpression`, `ParseBlockStatements`, `ExpandUse`, `ExpandNameof`, `ExpandMemoize` und `ExpandEnumToString` ignorieren `unit.Messages`. Zugriffe wie `.First()` oder `Children[0]` kÃ¶nnen werfen.
  - Umsetzung: Eine gemeinsame Hilfsmethode `ParseFragment(...)`, die Meldungen an `_messages` und den Aufrufknoten hÃ¤ngt und bei Fehlern `EmptyNode` liefert.
  - Test: Ein Makro mit syntaktisch kaputtem Template meldet einen Fehler statt einer Exception.
- [x] **M1.3 Argumente nur einmal auswerten.** `$x` wird bei jeder Verwendung neu eingesetzt. `#repeat(next()) { â€¦ }` ruft `next()` in jedem Durchlauf auf.
  - Umsetzung: Ein Argument, das kein Identifier und kein Literal ist und mehr als einmal verwendet wird, vorab in einen hygienischen Local binden (`let __arg_N = â€¦;`). Parameter der Art `expr` und `name`, die bewusst textuell eingesetzt werden, bleiben ausgenommen.
  - Offen: Ob `swap(a, b)` mit L-Werten wie `arr[i()]` einen eigenen Mechanismus braucht, etwa eine Parameterart `lvalue`.
- [x] **M1.4 `defer` auch bei vorzeitigem Verlassen ausfÃ¼hren.** Ein `return`, `throw` oder `break` vor dem Blockende Ã¼berspringt den verschobenen Code.
  - Umsetzung: Den Rest des Blocks nach `defer` in `try { â€¦ } finally { deferred }` einbetten, mehrere `defer` verschachtelt in umgekehrter Reihenfolge. Damit nutzen `defer` und `use` denselben Mechanismus (offener Punkt aus Phase 11).

## Phase M2 â€“ Semantik und Diagnosen (P1)

- [x] **M2.1 Kollisionsfreie Hygiene.** Der Suffix `__tmp_1` kann mit Nutzercode kollidieren, und Template-Locals ohne `__`-PrÃ¤fix werden gar nicht umbenannt.
  - Umsetzung: Alle Locals im Template umbenennen und einen Namen verwenden, den der Lexer fÃ¼r Nutzer nicht zulÃ¤sst (z. B. `tmp$m1`).
- [x] **M2.2 `deprecated` unabhÃ¤ngig von der Reihenfolge.** Ein Aufruf vor der Deklaration oder in einer frÃ¼heren Datei bekommt keine Warnung. AuÃŸerdem prÃ¼ft `WarnDeprecatedCalls` nur direkte Kinder.
  - Umsetzung: Markierungen schon in `Collect` einsammeln und die Warnungen in einem eigenen Durchlauf nach der Expansion erzeugen.
- [x] **M2.3 Diagnosen mit Position.** `AddError` nutzt `Message.Error(message)` ohne `TextFilePosition`.
  - Umsetzung: Die Position des Aufrufs mitgeben. Bei Fehlern in einer Expansion einen Hinweis â€žexpandiert aus `#name` in Zeile â€¦â€œ anhÃ¤ngen.
- [x] **M2.4 Doppelte Makronamen melden.** `Collect` Ã¼berschreibt still. Lokale Makros und Makros aus Bibliotheken verdrÃ¤ngen sich gegenseitig.
  - Umsetzung: Ein doppelter Name in derselben Kompilation ist ein Fehler. Ein lokales Makro hat Vorrang vor einem aus einer Bibliothek, mit Warnung.
- [x] **M2.5 Block-Parameter Ã¼ber den Typ erkennen.** Heute ist nur der Name `body` ein Block. `macro foo(b: block)` funktioniert nicht, und ein normaler Parameter `body` wird falsch behandelt.
  - Umsetzung: `ParameterKind` um `block` erweitern und `BlockParameter` Ã¼berall durch die Art ersetzen.
- [x] **M2.6 Globales Flag `_expandingTyped` entfernen.** WÃ¤hrend `ExpandTypedCall` werden auch verschachtelte typisierte Aufrufe sofort expandiert.
  - Umsetzung: Den Modus als Parameter durch `ExpandCall` reichen.
- [x] **M2.7 Typisierte Makros ohne doppelte Codeerzeugung.** `CreateTypedMacroValue` und `CreateTypeOfMacro` kompilieren das Argument, nur um seinen Typ zu lesen. Danach wird es in der Expansion noch einmal kompiliert. Das kann IL und Seiteneffekte verdoppeln.
  - Umsetzung: Eine reine Typabfrage (`InferType(node)`), die keinen Code erzeugt.

## Phase M3 â€“ Struktur (P2)

- [ ] **M3.1 Eingebaute Makros als Tabelle.** Die `if (name == â€¦)`-Kette in `ExpandCall` durch ein `Dictionary<string, BuiltinMacro>` ersetzen. Jedes eingebaute Makro wird damit testbar und lÃ¤sst sich einzeln dokumentieren.
- [ ] **M3.2 SonderfÃ¤lle Ã¼ber Attribute statt Ã¼ber Namen.** `debug_only` und `defer` sind Ã¼ber ihren Namen hart verdrahtet. Ein Nutzermakro mit diesem Namen erbt ihre Semantik.
  - Umsetzung: Attribute wie `[DebugOnly]` und `[Deferred]` in `Socordia.Runtime/CompilerService`, gesetzt in `System.scs`.
- [ ] **M3.3 `CompileTimeEvaluator` erweitern.** Heute geht nur `#typeof(p) == "X"`.
  - Umsetzung: `!=`, `&&`, `||`, `!`, `else if`-Ketten, mehrere Parameter und Konstanten wie `isDebug`.
  - Typnamen in Socordia-Schreibweise (`i32[]`) statt in .NET-Schreibweise (`Int32[]`). DafÃ¼r `len` in `System.scs` anpassen.
- [ ] **M3.4 Deklarierte Parametertypen prÃ¼fen.** `assert(condition: bool, â€¦)` und `dbg(expr: i32)` suggerieren eine TypprÃ¼fung, die nicht stattfindet.
  - Umsetzung: Nach der Expansion prÃ¼fen, ob das Argument zum deklarierten Typ passt, oder die Typen in `System.scs` durch `expr` ersetzen. HÃ¤ngt von M2.7 ab.
- [ ] **M3.5 Nur Makros in `MacroLibAttribute` speichern.** Heute landet der ganze Text jeder Datei mit einem Makro im Attribut, also auch normaler Code.
  - Umsetzung: Nur die Quelltextbereiche der `MacroDeclaration`s speichern, zusammen mit der `module`-Zeile.
- [ ] **M3.6 Referenzen per `MetadataLoadContext` lesen.** `Assembly.LoadFrom` in `Driver.ReferencedMacroSources` lÃ¤dt die Assembly in den Compilerprozess und sperrt die Datei.

## Phase M4 â€“ Performance (P2)

Vorher einen Benchmark anlegen (z. B. 1 000 Aufrufe von `swap`, `repeat` und `with_lock`), damit sich die Verbesserungen messen lassen.

- [ ] **M4.1 Klonen statt neu parsen.** Pro Aufruf wird das Template geparst, dazu jede Verwendung jedes Arguments und der Block. Der Parser hat die Argumente in `ParseMacroCall` bereits geparst, das Ergebnis wird verworfen.
  - Umsetzung: Eine `DeepClone()` fÃ¼r `AstNode`. Das Template wird einmal pro Makro geparst und gecacht, Argumente und Block werden fÃ¼r jede Verwendung geklont. Das lÃ¶st auch das Problem mit zwei Eltern pro Knoten, wegen dem neu geparst wird.
  - AbhÃ¤ngig von M1.2 (gemeinsame Hilfsmethode fÃ¼rs Parsen).
- [ ] **M4.2 Makro-Metadaten cachen.** `IsTyped`, die Parameterliste, `expectsBlock` und das Quote-Template werden bei jedem Aufruf neu berechnet. Einmal in `Collect` als `MacroInfo` ablegen.
- [ ] **M4.3 DurchlÃ¤ufe pro Knoten verringern.** `MoveDeferredToEnd` und `WarnDeprecatedCalls` laufen Ã¼ber jeden Knoten und bauen jeweils eine Liste. Nur bei BlÃ¶cken ausfÃ¼hren bzw. nur, wenn `_deferred` oder `_deprecated` nicht leer ist (entfÃ¤llt teilweise durch M1.4 und M2.2).
- [ ] **M4.4 `TypedMacroListener` ohne Listenkopie.** `parent.Children.ToList().IndexOf(node)` durch einen direkten Index ersetzen.
- [ ] **M4.5 Einfache eingebaute Makros direkt als AST.** `nameof` und `enum_to_string` bauen ihre Knoten direkt, statt einen Wrapper-Quelltext zu parsen.

## Phase M5 â€“ AufrÃ¤umen (P3)

- [ ] **M5.1 `SyntacticMacros.cs` auflÃ¶sen.** Die Datei ist auskommentierter LeMP-Altcode, aktiv ist nur `OpMap`. Die noch gewÃ¼nschten Teile (`+=`, `-=`, `*=`, `**`, `%`, `!!=`, OperatorÃ¼berladung) in den Parser oder die Lowering-Stage verschieben, den Rest lÃ¶schen. Den Verweis in [Phase 11](./ROADMAP.md#phase-11--macros-geplant) anpassen.
- [ ] **M5.2 Kommentare und Reihenfolge in `MacroExpander`.** Den verwaisten Kommentar Ã¼ber `ParameterNames` entfernen und die Felder (`_root`, `_deferred`, `_deprecated`, `_expansionCount`) an den Anfang der Klasse stellen.
- [ ] **M5.3 `MacroExpander` aufteilen.** Nach M3.1 in `MacroExpander` (Durchlauf), `TemplateInstantiator` (Parsen, Hygiene, Einsetzen) und `BuiltinMacros` (eingebaute Makros) trennen.

---

## AbhÃ¤ngigkeiten

| Punkt | HÃ¤ngt ab von |
|-------|--------------|
| M3.4  | M2.7 |
| M4.1  | M1.2 |
| M4.3  | M1.4, M2.2 |
| M5.3  | M3.1 |
| M1.4  | â€“ (ersetzt das Verschieben in `MoveDeferredToEnd`) |

## Offen (noch nicht entschieden)

- Ob L-Wert-Parameter (`swap`) eine eigene Parameterart bekommen (M1.3).
- Ob ein lokales Makro ein gleichnamiges Bibliotheksmakro Ã¼berschreiben darf oder ob das ein Fehler ist (M2.4).
- Ob die deklarierten Parametertypen geprÃ¼ft werden oder nur `expr`, `name`, `type` und `block` zulÃ¤ssig sind (M3.4).
