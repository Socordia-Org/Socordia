using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `from name [: type] in source [where predicate] select result`. The compiler finds the `Where` and `Select` methods of
// the source itself, so any type that offers them can be queried, as in C#.
public class QueryExpression : AstNode
{
    public QueryExpression(string variable, TypeName? variableType, AstNode source, AstNode? predicate, AstNode result)
    {
        Properties.Set(nameof(Variable), variable);
        Properties.Set(nameof(VariableType), variableType);
        Children.Add(source);
        Children.Add(result);
        if (predicate is not null)
        {
            Children.Add(predicate);
        }
    }

    public string Variable => Properties.GetOrThrow<string>(nameof(Variable));

    // The type written after the variable, or null when the type comes from the source.
    public TypeName? VariableType => Properties.GetOrDefault<TypeName?>(nameof(VariableType));

    public AstNode Source => Children[0];
    public AstNode Result => Children[1];
    public AstNode? Predicate => Children.Count == 3 ? Children[2] : null;
}
