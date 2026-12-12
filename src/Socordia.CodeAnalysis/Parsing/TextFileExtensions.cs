using MrKWatkins.Ast.Position;

namespace Socordia.CodeAnalysis.Parsing;

public static class TextFileExtensions
{
    // Error positions can point past the end of the document (typically at EOF). CreatePosition throws
    // for those, so every error position is clamped to the document before it is created.
    public static TextFilePosition SafePosition(this TextFile document, int start, int length, int line, int column)
    {
        var lineCount = Math.Max(1, document.Lines.Count);
        var clampedLine = Math.Clamp(line, 0, lineCount - 1);
        var clampedColumn = Math.Clamp(column, 0, Math.Max(0, document.Lines[clampedLine].Length - 1));
        var clampedStart = Math.Clamp(start, 0, Math.Max(0, document.Length - 1));
        var clampedLength = Math.Clamp(length, 0, document.Length - clampedStart);

        return document.CreatePosition(clampedStart, clampedLength, clampedLine, clampedColumn);
    }
}