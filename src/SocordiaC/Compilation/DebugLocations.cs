using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Socordia.CodeAnalysis.AST;
using SocordiaC.Compilation;

namespace SocordiaC.Compilation;

// Maps the source spans of AST nodes to the debug locations that Cilica turns into sequence points.
// One DebugSourceDocument is created per source file, so every location of a file refers to the same document.
public static class DebugLocations
{
    private static readonly Dictionary<string, DebugSourceDocument> Documents = new(StringComparer.OrdinalIgnoreCase);

    // The location of a node, or null when the node has no span, which hides its sequence point.
    public static DebugSourceLocation? For(AstNode node, string fileName, string text)
    {
        return node.Span is { } span ? For(span, fileName, text) : null;
    }

    public static DebugSourceLocation? For((int Start, int End) span, string fileName, string text)
    {
        if (span.Start < 0 || span.End > text.Length || span.Start > span.End)
            return null;

        var (startLine, startColumn) = LineAndColumn(text, span.Start);
        var (endLine, endColumn) = LineAndColumn(text, span.End);

        return new DebugSourceLocation(DocumentFor(fileName), startLine, endLine, startColumn, endColumn);
    }

    // Cilica's SequencePointBuilder reads the method's original document from the method's debug symbols. A newly
    // compiled method has none yet, so it falls back to an empty document and every sequence point without an
    // explicit document change ends up in that empty document. Giving the method its document before generating
    // code keeps the points in the source file.
    public static SequencePointBuilder? SequencePointsFor(Driver driver, MethodDef method, string sourceName,
        string sourceText)
    {
        if (!driver.Settings.DebugSymbols || sourceText.Length == 0 || sourceName.Length == 0)
            return null;

        var document = DocumentFor(sourceName);
        method.Module.GetDebugSymbols(create: true)?.SetMethodSymbols(method,
            new MethodDebugSymbols { Document = document, SequencePoints = [] });

        return new SequencePointBuilder(method);
    }

    private static DebugSourceDocument DocumentFor(string fileName)
    {
        if (!Documents.TryGetValue(fileName, out var document))
        {
            document = new DebugSourceDocument { Name = fileName };
            Documents[fileName] = document;
        }

        return document;
    }

    // Lines and columns are 1-based, as the debug format expects.
    private static (int Line, int Column) LineAndColumn(string text, int offset)
    {
        var line = 1;
        var lineStart = 0;

        for (var i = 0; i < offset; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (line, offset - lineStart + 1);
    }

    // The compilation unit whose tree contains the node, which owns the file name and text the node came from.
    public static (string Name, string Text) SourceOf(Driver driver, AstNode node)
    {
        foreach (var unit in driver.Trees)
        {
            if (Contains(unit.Declarations, node))
                return (unit.Document.Name, unit.Document.Text);
        }

        return (string.Empty, string.Empty);
    }

    private static bool Contains(AstNode root, AstNode target)
    {
        if (ReferenceEquals(root, target))
            return true;

        foreach (var child in root.Children)
        {
            if (Contains(child, target))
                return true;
        }

        return false;
    }
}
