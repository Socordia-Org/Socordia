using Socordia.CodeAnalysis.AST;

namespace Socordia.Semantics.Symbols;

// A document of the snapshot, named the way the compiler names it: by its file path or its inline name.
public sealed record DocumentId(string Name)
{
    public static DocumentId Of(CompilationUnit unit) => new(unit.Document.Name);

    public override string ToString() => Name;
}
