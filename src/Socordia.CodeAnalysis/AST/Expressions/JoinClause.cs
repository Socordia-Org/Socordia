namespace Socordia.CodeAnalysis.AST.Expressions;

// `join name in source on outer equals inner [into group]`. The variable, the source, and the two keys are its children,
// and the name after `into` is a property, so the clause has a span of its own.
public class JoinClause : AstNode
{
    public JoinClause(Identifier variable, AstNode source, AstNode outerKey, AstNode innerKey, Identifier? into)
    {
        Children.Add(variable);
        Children.Add(source);
        Children.Add(outerKey);
        Children.Add(innerKey);
        Properties.Set(nameof(Into), into);
    }

    public Identifier Variable => (Identifier)Children[0];
    public AstNode Source => Children[1];
    public AstNode OuterKey => Children[2];
    public AstNode InnerKey => Children[3];

    // The name bound to the matches of each outer element, when the join is a group join.
    public Identifier? Into => Properties.GetOrDefault<Identifier?>(nameof(Into));
}
