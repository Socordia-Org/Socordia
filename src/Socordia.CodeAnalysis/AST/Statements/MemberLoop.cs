using Socordia.CodeAnalysis.Mixins.Templates;

namespace Socordia.CodeAnalysis.AST.Statements;

// `$fields { … }` or `$properties { … }` in the body of a mixin: the statements stand once per member of the kind on
// the type that includes the mixin. It is an EmptyNode for every stage that does not know mixins, so the declaration
// compiles as it did when the parser skipped the block. The statements are children of the node.
public class MemberLoop : EmptyNode
{
    public MemberLoop(MixinMemberKindName kind, string separator, IEnumerable<AstNode> body)
    {
        Properties.Set(nameof(Kind), kind);
        Properties.Set(nameof(Separator), separator);

        foreach (var statement in body)
            Children.Add(statement);
    }

    public MixinMemberKindName Kind => Properties.GetOrThrow<MixinMemberKindName>(nameof(Kind));

    public string Separator => Properties.GetOrThrow<string>(nameof(Separator));
}
