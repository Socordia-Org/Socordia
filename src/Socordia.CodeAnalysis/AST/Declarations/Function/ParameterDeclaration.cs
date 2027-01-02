using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class ParameterDeclaration : Declaration
{
    public ParameterDeclaration(AstNode type, string name, AstNode? defaultValue, bool assertNotNull,
        List<Attribute> attributes, bool isOut, bool isMutable = false, bool isParams = false)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(DefaultValue), defaultValue);
        Properties.Set(nameof(AssertNotNull), assertNotNull);
        Properties.Set(nameof(Attributes), attributes);
        Properties.Set(nameof(IsOut), isOut);
        Properties.Set(nameof(IsMutable), isMutable);
        Properties.Set(nameof(IsParams), isParams);

        Children.Add(type);
    }

    public string Name
    {
        get => Properties.GetOrThrow<string>(nameof(Name));
        set => Properties.Set(nameof(Name), value);
    }
    public AstNode? DefaultValue => Properties.GetOrDefault<AstNode?>(nameof(DefaultValue));
    public bool AssertNotNull => Properties.GetOrDefault<bool>(nameof(AssertNotNull));

    public bool IsOut => Properties.GetOrDefault<bool>(nameof(IsOut));

    // A parameter is immutable unless it is marked `mut`; a primary constructor generates a writable property for it.
    public bool IsMutable => Properties.GetOrDefault<bool>(nameof(IsMutable));

    // A params parameter collects the extra arguments of a call: `...values: f32` is declared as `f32[]`.
    public bool IsParams => Properties.GetOrDefault<bool>(nameof(IsParams));

    public TypeName Type => (TypeName)Children[0];

    // `(x, y): Point` binds the parts of the argument to these names, in order. Empty for a plain parameter.
    public List<string> PatternNames
    {
        get => Properties.GetOrDefault<List<string>>(nameof(PatternNames)) ?? [];
        set => Properties.Set(nameof(PatternNames), value);
    }

    // The same pattern as a tree, so a nested part such as `(x, y)` in `((x, y), z)` keeps its grouping. Null for a
    // plain parameter.
    public PatternNode? PatternTree
    {
        get => Properties.GetOrDefault<PatternNode>(nameof(PatternTree));
        set => Properties.Set(nameof(PatternTree), value);
    }
}