namespace Socordia.CodeAnalysis.AST.Expressions;

// `$code(write, $field)` in the body of a mixin: the code of the rule that fits the declared type of the field, applied
// to the subject. It is a `Placeholder` named `code` for every stage that does not know rules, so the declaration reads
// as it did when the parser skipped the arguments. The subject is the second child.
public class RuleCode : Placeholder
{
    public RuleCode(Identifier name, string side, AstNode subject) : base(name)
    {
        Properties.Set(nameof(Side), side);
        Children.Add(subject);
    }

    // The side of the rule, such as `write` or `read`.
    public string Side => Properties.GetOrThrow<string>(nameof(Side));

    public AstNode Subject => Children[1];
}
