using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.CodeAnalysis.Macros;

// A macro argument parsed as an expression, with its original text kept so a captured node can be pasted back out.
internal sealed class MacroArgumentExpression
{
    private const string Prefix = "func __match_node__() { let __value__ = ";
    private readonly string _wrapped;

    private MacroArgumentExpression(AstNode root, string wrapped)
    {
        Root = root;
        _wrapped = wrapped;
    }

    public AstNode Root { get; }

    public static MacroArgumentExpression? Parse(string source)
    {
        var wrapped = Prefix + source + "; }";
        var unit = CompilationUnit.FromText("inline.sc", wrapped);
        if (unit.Messages.Any(message => message.Severity == MessageSeverity.Error))
        {
            return null;
        }

        var function = unit.Declarations.Children.OfType<FunctionDefinition>().FirstOrDefault();
        var statement = function?.Body?.Children.OfType<VariableStatement>().FirstOrDefault();
        if (statement?.Initializer is not { } expression)
        {
            return null;
        }

        statement.Children.Remove(expression);
        return new MacroArgumentExpression(expression, wrapped);
    }

    public string SourceOf(AstNode node)
    {
        if (node.Span is { } span && span.Start >= Prefix.Length && span.End <= _wrapped.Length
            && span.End >= span.Start)
        {
            return _wrapped.Substring(span.Start, span.End - span.Start);
        }

        return node.SourceText ?? node.ToString() ?? string.Empty;
    }
}
