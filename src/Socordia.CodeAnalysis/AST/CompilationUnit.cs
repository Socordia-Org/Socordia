using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.AST;

public sealed class CompilationUnit
{
    public RootBlock Declarations { get; set; } = new([]);
    public TextFile Document { get; internal set; }
    public List<Message> Messages { get; set; } = [];

    public static CompilationUnit FromFile(string filename)
    {
        var document = new TextFile(filename, File.ReadAllText(filename));

        return Parser.Parse(document);
    }

    public static CompilationUnit FromText(string text)
    {
        return FromText("inline.sc", text);
    }

    // Tools parse text that has not been saved yet, but still need the document to carry its real path.
    public static CompilationUnit FromText(string documentName, string text)
    {
        return Parser.Parse(new TextFile(documentName, text));
    }
}