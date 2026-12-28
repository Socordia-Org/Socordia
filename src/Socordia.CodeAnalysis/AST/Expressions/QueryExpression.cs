using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

// `from name [: type] in source [let name = value]* [where predicate] select result`. The compiler finds the `Where` and
// `Select` methods of the source itself, so any type that offers them can be queried, as in C#.
public class QueryExpression : AstNode
{
    public QueryExpression(string variable, TypeName? variableType, AstNode source, List<LetClause> lets,
        AstNode? predicate, AstNode result)
    {
        Properties.Set(nameof(Variable), variable);
        Properties.Set(nameof(VariableType), variableType);
        Properties.Set(nameof(LetCount), lets.Count);

        // An incomplete query has no source or no result yet, so only the parts that were parsed are kept as children.
        // The positions of the children stay fixed, so a missing source or result is left as a placeholder node.
        Children.Add(source ?? new EmptyNode());
        Children.Add(result ?? new EmptyNode());
        foreach (var let in lets)
        {
            Children.Add(let);
        }

        if (predicate is not null)
        {
            Children.Add(predicate);
        }
    }

    public string Variable => Properties.GetOrThrow<string>(nameof(Variable));

    // The type written after the variable, or null when the type comes from the source.
    public TypeName? VariableType => Properties.GetOrDefault<TypeName?>(nameof(VariableType));

    private int LetCount => Properties.GetOrDefault<int>(nameof(LetCount));

    public AstNode Source => Children[0];
    public AstNode Result => Children[1];

    // The `let` clauses in order. Each one can read the variables of the clauses before it.
    public IEnumerable<LetClause> Lets => Children.Skip(2).Take(LetCount).Cast<LetClause>();

    public AstNode? Predicate => Children.Count > 2 + LetCount ? Children[2 + LetCount] : null;
}

// A `let name = value` clause of a query. Its name and value are its children, so it has a span of its own.
public class LetClause : AstNode
{
    public LetClause(Identifier name, AstNode value)
    {
        Children.Add(name);
        Children.Add(value);
    }

    public Identifier Name => (Identifier)Children[0];
    public AstNode Value => Children[1];
}
