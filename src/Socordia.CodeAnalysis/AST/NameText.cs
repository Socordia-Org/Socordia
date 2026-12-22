namespace Socordia.CodeAnalysis.AST;

// Text rules for dotted names, shared by the analyzers, macro and mixin expansion and the semantics binder.
public static class NameText
{
    public static string LastSegment(string name) => name[(name.LastIndexOf('.') + 1)..];
}
