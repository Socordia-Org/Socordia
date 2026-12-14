# ADR 0006: Unit-Gruppen als Typnamen in importierende Module

- **Status:** Angenommen
- **Datum:** 2026-12-14
- **Bezug:** ADR 0003 (Unit-Konvertierungsregeln), ADR 0004 (Präfix-Automatik)

## Kontext

`unit_group mass of f64 { kg; g; … }` gibt einem Typ einen Namen: `let m: mass` meint die Basiseinheit der Gruppe.
Bis jetzt entstand dieser Alias nur im Scope des Dokuments, das die Gruppe deklariert (`UnitGroupAliasListener` schreibt
ihn in den `RootBlock` seines eigenen Baumes). Ein Programm, das die Bibliothek nur referenziert, konnte `mass` deshalb
nicht verwenden — der Name war im Consumer unbekannt, obwohl das Modul importiert war. Dasselbe galt für zwei Dateien
einer Kompilation, wenn nur eine die Gruppe deklarierte.

## Entscheidungen

1. **Der Gruppenname reist als Annotation auf der Basiseinheit.** `CollectUnitsListener` versieht die Basiseinheit jeder
   Gruppe mit `@UnitGroup("<name>")` (`Socordia.Runtime/CompilerService/UnitGroupAttribute`, `AllowMultiple`). Die
   Zuordnung „Gruppenname → Typ“ liegt damit in den Metadaten des Assemblies, wie schon `@Prefixed` (ADR 0004).
2. **Die Auflösung fällt auf die Annotation zurück.** `Utils.FindUnitGroup` sucht erst die Typen der eigenen
   Kompilation, dann die Typen der Referenzen. Ein Name, der weder Typ noch Präfix-Unit ist, wird so zur Basiseinheit
   seiner Gruppe.
3. **Die Sichtbarkeit bleibt die der Imports.** Referenz-Gruppen zählen nur, wenn der Namensraum der Bibliothek für den
   Knoten sichtbar ist (`VisibleNamespaces`, also Imports und `--reference-namespace`). `--no-default-imports` verbirgt
   die Gruppen damit genauso wie die Einheiten selbst.
4. **Der lokale Alias bleibt.** `UnitGroupAliasListener` schreibt den Namen weiterhin in den Scope des deklarierenden
   Dokuments; die Annotation deckt die Fälle ab, in denen der Scope nicht reicht (Consumer, andere Datei derselben
   Kompilation).
5. **Die Gruppen werden vor den Typen gesammelt.** `CollectUnitGroupsStage` (vorher `CollectPrefixedUnitsStage`) merkt
   sich jede Gruppe mit ihrer Basiseinheit, damit `CollectUnitsListener` die Annotation schreiben kann. Der Durchgang
   erledigt weiterhin die Präfix-Auflösung; der Name sagt jetzt, was er wirklich tut.

## Folgen

- **Verhalten:** `let m: mass`, `func f(x: length): length` und `unit pixel` funktionieren in jedem Modul, das die
  Bibliothek referenziert. `DefaultImportTests.BaseUnitGroupNames_AreUsableInAConsumer` prüft `mass`, `length` und
  `pixel` über eine geladene Assembly; `NoDefaultImports_HidesBaseUnitGroupNames` prüft, dass ohne Default-Imports kein
  Gruppenname auflöst.
- **Kosten:** Die Gruppen der Referenzen werden einmal pro Kompilation aus den Typen der Assemblies gelesen
  (`Utils.UnitGroupsOfReferences`, verworfen in `Driver.Create` über `Utils.ForgetUnitGroups`). Der Scan läuft erst,
  wenn ein Name nicht aufgelöst werden konnte.
- **Grenzen:** Zwei Gruppen mit demselben Namen in verschiedenen Modulen sind nicht unterschieden — der Name ist global
  eindeutig, wie die Gruppen selbst. Eine Gruppe, deren Basiseinheit nicht deklariert ist, bekommt keine Annotation und
  löst damit nirgends auf.
- **Kein neues Schlüsselwort, keine neue Syntax** an der Verwendungsstelle.
