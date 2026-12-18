using Socordia.CodeAnalysis.Mixins.Templates;

namespace Socordia.CodeAnalysis.AST.Declarations;

// `$fields(", ") { out __$field: $fieldType }` or `$properties(", ") { out __$property: $propertyType }` in the
// parameter list of a mixin member: one parameter per member of the kind on the type that includes the mixin. It is no
// parameter of the signature (`Signature.Parameters` leaves it out), so every stage that does not know mixins sees the
// empty list it saw when the parser skipped the loop. The name and the type are the ones written in the block, with
// the placeholders still in them.
public class MemberLoopParameter : ParameterDeclaration
{
    public MemberLoopParameter(MixinMemberKindName kind, AstNode type, string name, bool isOut, string separator)
        : base(type, name, null, false, [], isOut)
    {
        Properties.Set(nameof(Kind), kind);
        Properties.Set(nameof(Separator), separator);
    }

    public MixinMemberKindName Kind => Properties.GetOrThrow<MixinMemberKindName>(nameof(Kind));

    public string Separator => Properties.GetOrThrow<string>(nameof(Separator));
}
