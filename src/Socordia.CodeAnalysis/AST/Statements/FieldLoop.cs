namespace Socordia.CodeAnalysis.AST.Statements;

// `$fields { … }` in the body of a mixin: the statements stand once per field of the type that includes the mixin. It
// is an EmptyNode for every stage that does not know mixins, so the declaration compiles as it did when the parser
// skipped the block. The statements are children of the node.
public class FieldLoop : EmptyNode
{
    public FieldLoop(string separator, IEnumerable<AstNode> body)
    {
        Properties.Set(nameof(Separator), separator);

        foreach (var statement in body)
            Children.Add(statement);
    }

    public string Separator => Properties.GetOrThrow<string>(nameof(Separator));
}
