# ADR 0002: Eigener Macroprocessor statt Loyc/LeMP

- **Status:** Vorgeschlagen (Punkte 1 bis 3 entschieden, Umsetzung offen)
- **Datum:** 2026-12-11

## Kontext

Socordia nutzt `Loyc.Syntax` und `LeMP` für Makros. Die Abhängigkeit ist tief verankert: `SyntaxTree.cs`, `QuoteMacro.cs`, `SyntacticMacros.cs` und `BuiltInMacros.cs` arbeiten direkt auf dem generischen Knotentyp `LNode`. Die Makro-Grammatik im Parser (`MacroDeclaration`, `MacroBlockDeclaration`, `MacroBlockStatement`) ist auskommentiert, es gibt also heute keine funktionierende Makro-Syntax.

## Entscheidungen

1. **Knotenmodell:** Makros arbeiten auf der bestehenden typisierten AST (`AstNode` mit `Children`/`Properties`). Kein generischer Baum wie `LNode`.
2. **Makro-Syntax in `.scs`:** Eigene Syntax, aufbauend auf vorhandenen Tokens. Vorschlag siehe unten.
3. **Umfang:** Vollständige Ablösung von `Loyc.Syntax` und `LeMP` inklusive Neuschreibung der Tests.

## Vorgeschlagene Syntax

Ein Makro wird mit dem Schlüsselwort `macro` deklariert. Ein Makroaufruf beginnt mit `@`.

```
macro todo(message: string) {
    // Ersetzt den Aufruf durch eine Konstante
}

func main() {
    @todo("refactor later");
}
```

- `macro name(params) { ... }` definiert ein Makro. Die Parameter sind typisiert, wie normale Funktionsparameter.
- `@name(args)` ist der Aufruf. Die Expansion passiert vor der Validierung.
- `$name` referenziert eine Variable im Makro-Scope (Platzhalter für Konstrukte wie `static deconstruct()`).

## Konsequenzen

- **Positiv:** Keine Abhängigkeit von Loyc/LeMP mehr. Die Makros arbeiten auf derselben AST wie der Rest des Compilers.
- **Negativ:** Die bestehenden LeMP-Makros (`todo`, `deconstruct`, `tryDeconstruct`, `QuoteMacro`) müssen neu geschrieben werden.
- **Hygiene:** Variablen, die ein Makro einführt, erhalten pro Expansion einen eindeutigen Namen. Nutzercode sieht diese Namen nicht.
- **Rekursion:** Erlaubt, mit fester Tiefengrenze 64. Überschreitet eine Expansion die Grenze, ist das ein Compilerfehler.
- **Expansionsreihenfolge:** Von innen nach außen. Argumente werden vor dem Makro expandiert.

## Verworfene Alternativen

- **Loyc/LeMP beibehalten:** Hält die Abhängigkeit und das generische Modell aufrecht.
- **Makros als C#-Methoden:** Entspricht dem bisherigen `[LexicalMacro]`-Stil, aber die Makros blieben in C# statt in `.scs`.