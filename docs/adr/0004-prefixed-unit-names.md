# ADR 0004: Präfix-Automatik für Unit-Namen

- **Status:** Angenommen
- **Datum:** 2026-12-14
- **Bezug:** Phase 7 ([ROADMAP.md](../ROADMAP.md)), ADR 0003 (Unit-Konvertierungsregeln)

## Kontext

Bis jetzt musste jede Vielfacheinheit deklariert werden: `unit kW of f64;` plus `rules for W { to kW … }`. Die
Basisbibliothek enthielt dafür 133 Einheiten, davon ein großer Teil reine Präfix-Varianten (`mA`, `kA`, `kHz`, `MHz`,
`GHz`, `kW`, `MW`, `kJ`, `MJ`, `kPa`, `MPa`, `mV`, `kV`, `mg`, `ms`, `ml`, …). Die Namen kollidierten dabei: der
Parser baut den Typnamen mit `ToPascalCase`, sodass `mW` und `MW` beide zu `MW` wurden. Das wurde von Hand mit
ausgeschriebenen Namen (`milliwatt`, `millinewton`, `MW`) umgangen, was den eigenen Zweck der kurzen Namen aufhob.

## Entscheidungen

1. **Implizite Auflösung (Design A).** Ein Unit-Name, der keinem deklarierten Typ entspricht, wird in Präfix und
   Rest-Unit zerlegt. Es gibt keine neue Syntax an der Verwendungsstelle: `kW`, `cm`, `mg`, `GHz` funktionieren ohne
   Deklaration.
2. **Präfixliste.** `k` 10³, `M` 10⁶, `G` 10⁹, `T` 10¹², `m` 10⁻³, `c` 10⁻², `d` 10⁻¹, `n` 10⁻⁹. Kein `µ` (nicht ASCII,
   die Quellen sind UTF-8, aber der Typname müsste es umschreiben), keine binären Präfixe: `KiB`/`MiB` bleiben
   ausgeschrieben in `Data.scs`, damit `kB` und `KiB` nie gleich werden.
3. **Zerlegung nur innerhalb einer Familie.** Ein Präfix greift nur, wenn der Rest Mitglied einer `unit_group` ist, die
   `prefixed` trägt. Das hält `min` (Milli + `in`) für sich, und `in` ist ohnehin Schlüsselwort. Eine zweite Familie mit
   demselben Präfix-Namen ist ein Fehler mit Position, kein stiller Gewinner.
4. **Längstes Präfix zuerst.** Die Prüfung läuft über eine nach Symbollänge absteigend sortierte Liste. Heute sind
   alle Symbole ein Zeichen; die Ordnung hält das Verhalten, falls ein längeres Präfix dazukommt.
5. **Eine deklarierte Unit schlägt immer die synthetisierte.** Die Auflösung sucht erst den geschriebenen Namen
   (`toPascalCase`) im Modul und in den Referenzen; erst wenn dort nichts steht, wird zerlegt. `unit km of f64;` bleibt
   also der Typ `Km`, auch wenn `KiloMetre` möglich wäre.
6. **Typname ausgeschrieben.** Der Typ heißt `<PräfixName><Unit>`, also `KiloWatt`, `MegaWatt`, `MilliWatt`,
   `CentiMetre`. Die Unit-Wörter stehen in einer Tabelle (`UnitPrefixes.Words`) im Compiler; eine Unit, die dort nicht
   steht, bekommt einen Pascal-cased Namen. Genau diese Schreibweise löst die Kollisionen: `mN`/`MN` sind
   `MilliNewton`/`MegaNewton`, `mW`/`MW` sind `MilliWatt`/`MegaWatt`.
7. **Die synthetisierte Unit konvertiert gegen die Rest-Unit, nicht gegen die Basis.** `kW` hat die Regeln
   `kW ↔ W` mit dem Faktor 1000. Der Weg zur Basis entsteht transitiv über die Regeln der Rest-Unit (`Wh ↔ J`), so
   bleibt die Automatik bei einer Ebene und kennt keine Fachfaktoren.
8. **`prefixed` ist ein kontextuelles Wort**, kein reserviertes Schlüsselwort: es steht hinter der Mitgliederliste
   (`unit_group power of f64 { W; } prefixed`) und bleibt sonst als Name verwendbar.
9. **Vor-Durchgang statt lazy.** Die Typen entstehen in `CollectPrefixedUnitsStage` vor `CollectTypesStage`, die Regeln
   in `EmitPrefixedUnitConversionsStage` nach dem Einsammeln der deklarierten Typen und vor jeder Body-Kompilierung.
   Damit hängt kein Ergebnis von der Reihenfolge der Body-Kompilierung ab.
10. **Die Präfix-Erlaubnis reist ins Assembly.** `CollectUnitsListener` versieht jede Unit einer `prefixed`-Gruppe mit
    `@Prefixed`. Ein Consumer, der die Bibliothek referenziert, liest die Annotation und baut seine Präfix-Units
    (`kW`, `nW`, …) selbst; die Regeln verbinden die lokale Unit mit der Unit der Bibliothek, weil die Regelsuche seit
    dieser Änderung die `Globals` aller Namensräume und der Referenzen als einen Graphen durchsucht.

## Offene Kante: `kWh`

`kWh` ist Präfix + `Wh`, und `Wh` ist keine Basiseinheit (3600 J). Entschieden: die Energie-Familie hat zwei Ebenen.
`J` ist die Basis, `Wh` und `cal` sind Mitglieder mit eigener Präfix-Erlaubnis. Die Regeln `Wh ↔ J` und `cal ↔ J`
bleiben handgeschrieben, die Automatik fügt `kWh ↔ Wh` und `kcal ↔ cal` hinzu. `1<kWh>` in `J` ergibt damit
3 600 000 J, transitiv über zwei Regeln; `DefaultImportTests.BasePrefixedUnit_IsUsableAndConverts` prüft es über eine
geladene Assembly. Dasselbe Muster trägt `mAh` (Ladung: `C` Basis, `Ah` Mitglied).

## Folgen und Grenzen

- **Quadrat- und Kubik-Einheiten sind nicht prefixed.** Ein Präfix auf `m²`/`m³` skaliert das Quadrat bzw. den Kubus,
  nicht die Seite: `cm²` ist 10⁻⁴ m² und nicht 10⁻² m². `Area.scs` hat deshalb eine Gruppe ohne `prefixed`, und
  `Volume.scs` markiert nur die Liter-Familie: `ml`, `cl`, `dl` entstehen, `cm³`, `dm³`, `mm³`, `km³` bleiben
  deklariert. Eine nicht deklarierte Form wie `nm³` würde als `NanoM3` = 10⁻⁹ m³ gelesen, also als Präfix auf den
  Kubus — konsistent, aber nicht die physikalische (nm)³.
- **`h` ist kein Präfix.** `hPa` und `hl` bleiben deklariert.
- **`t`/`T`, `s`/`S`, `h`/`H` bleiben ausgeschrieben** (`tonne`, `tesla`, `s`, `siemens`, `h`, `henry`): sie sind keine
  Präfix-Fälle, `ToPascalCase` würde sie weiterhin auf denselben Typnamen abbilden. Die kurzen Namen können erst
  zurückkommen, wenn die Typnamenbildung selbst zwischen Groß- und Kleinschreibung unterscheidet.
- **Verpackung.** `Socordia.Base.scsproj` baut gegen das veröffentlichte `Socordia.Sdk/0.2.0`; dessen Compiler kennt
  `prefixed` noch nicht. Die Basisbibliothek wird deshalb von den Tests mit dem lokalen Compiler gebaut
  (`CompilerRunner.BaseLibrarySources`); ein neues SDK-Paket ist Voraussetzung für den Paket-Build der Bibliothek.
- **Doppelte Typen pro Consumer.** Jede Kompilation, die eine Präfix-Unit benutzt, definiert sie selbst. Zwei
  Assemblies haben damit je ein eigenes `KiloWatt`; sie sind über die Regeln der Bibliothek konvertierbar, aber nicht
  derselbe Typ. Das ist die Folge von Design A und wird bewusst in Kauf genommen.
