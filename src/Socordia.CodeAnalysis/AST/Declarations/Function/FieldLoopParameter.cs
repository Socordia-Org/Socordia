namespace Socordia.CodeAnalysis.AST.Declarations;

// `$fields(", ") { out __$field: $fieldType }` in the parameter list of a mixin member: one parameter per field of the
// type that includes the mixin. It is no parameter of the signature (`Signature.Parameters` leaves it out), so every
// stage that does not know mixins sees the empty list it saw when the parser skipped the loop. The name and the type
// are the ones written in the block, with the placeholders still in them.
public class FieldLoopParameter : ParameterDeclaration
{
    public FieldLoopParameter(AstNode type, string name, bool isOut, string separator)
        : base(type, name, null, false, [], isOut)
    {
        Properties.Set(nameof(Separator), separator);
    }

    public string Separator => Properties.GetOrThrow<string>(nameof(Separator));
}
