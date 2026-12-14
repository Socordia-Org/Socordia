# Hinweise für Beiträge (auch für KI-Agenten)

## C#-Stil

- **Immer Collection-Expressions statt `ToArray()`.** `x.ToArray()` wird zu `[.. x]`, `seq.Select(f).ToArray()`
  zu `[.. seq.Select(f)]`. Gilt auch für `ToList()` und `new T[] { ... }`.
  - Fehlt der Zieltyp (`var`), den Typ hinschreiben: `Value[] args = [.. ...];`.
  - `Container<T>` aus OmniSharp kennt kein `Add`; dort den Konstruktor mit Collection-Expression füllen:
    `new Container<T>([.. ...])`.
- Als Stilregel hinterlegt in `src/.editorconfig` (`dotnet_style_prefer_collection_expression`).

## Sprache Socordia

- Lokale Variablen beginnen mit `let`, nicht mit `var`.
- Es gibt kein `this.`; ein Parameter verdeckt ein gleichnamiges Feld des Typs.
- Ein Programm nutzt die freien Funktionen einer Bibliothek über `--reference-namespace <NS>`; der
  Assembly-Name der Ausgabe ist der `--root-namespace` (sonst `Socordia.Output`).
