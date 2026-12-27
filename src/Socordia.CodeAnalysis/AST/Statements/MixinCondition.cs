namespace Socordia.CodeAnalysis.AST.Statements;

// `$if condition { … } $else { … }` in the body of a mixin: the condition is written as text, the branch it chooses is
// kept as statements in the children. It is an EmptyNode for every stage that does not know mixins, so the declaration
// compiles as it did when the parser skipped the placeholder.
public class MixinCondition : EmptyNode
{
    public MixinCondition(string condition, Block then, Block? otherwise)
    {
        Properties.Set(nameof(Condition), condition);
        Children.Add(then);

        if (otherwise is not null)
            Children.Add(otherwise);
    }

    public string Condition => Properties.GetOrThrow<string>(nameof(Condition));

    public Block Then => (Block)Children.First;

    public Block? Else => Children.Count > 1 ? (Block)Children.Last : null;
}
