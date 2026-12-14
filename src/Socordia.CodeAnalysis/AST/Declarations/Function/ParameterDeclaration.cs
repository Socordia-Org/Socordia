using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class ParameterDeclaration : Declaration
{
    public ParameterDeclaration(AstNode type, string name, AstNode? defaultValue, bool assertNotNull,
        List<Annotation> annotations, bool isOut, bool isMutable = false, bool isParams = false)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(DefaultValue), defaultValue);
        Properties.Set(nameof(AssertNotNull), assertNotNull);
        Properties.Set(nameof(Annotations), annotations);
        Properties.Set(nameof(IsOut), isOut);
        Properties.Set(nameof(IsMutable), isMutable);
        Properties.Set(nameof(IsParams), isParams);

        Children.Add(type);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public AstNode? DefaultValue => Properties.GetOrDefault<AstNode?>(nameof(DefaultValue));
    public bool AssertNotNull => Properties.GetOrDefault<bool>(nameof(AssertNotNull));

    public bool IsOut => Properties.GetOrDefault<bool>(nameof(IsOut));

    // Only a primary constructor reads this: the property a `mut` parameter generates is writable.
    public bool IsMutable => Properties.GetOrDefault<bool>(nameof(IsMutable));

    // A params parameter collects the extra arguments of a call: `...values: f32` is declared as `f32[]`.
    public bool IsParams => Properties.GetOrDefault<bool>(nameof(IsParams));

    public TypeName Type => (TypeName)Children[0];
}