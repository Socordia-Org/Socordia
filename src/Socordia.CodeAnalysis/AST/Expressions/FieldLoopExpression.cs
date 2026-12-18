namespace Socordia.CodeAnalysis.AST.Expressions;

// `$fields(' + ", " + ') { $field }` in the body of a mixin: the expression stands once per field of the type that
// includes the mixin, and the separator is written between two of them. It is a `Placeholder` named `fields` for every
// stage that does not know loops, so the declaration reads as it did when the parser skipped the block. The expression
// is the second child, and the separator is the text between the quotes of its string, without the operator.
public class FieldLoopExpression : Placeholder
{
    public FieldLoopExpression(Identifier name, string @operator, string separator, AstNode body) : base(name)
    {
        Properties.Set(nameof(Operator), @operator);
        Properties.Set(nameof(Separator), separator);
        Children.Add(body);
    }

    // The operator that joins two repetitions, such as `+`.
    public string Operator => Properties.GetOrThrow<string>(nameof(Operator));

    public string Separator => Properties.GetOrThrow<string>(nameof(Separator));

    public AstNode Body => Children[1];
}
