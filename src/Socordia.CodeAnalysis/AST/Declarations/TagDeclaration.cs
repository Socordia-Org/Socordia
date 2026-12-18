using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

// `tag port(value: i32) where value >= 1 && value <= 65535;` declares a named value condition on a concrete base type.
// `tag not_empty<T>(value: IList<T>) where value.Count > 0;` is generic over the type parameters before the parameter
// list; the `Evaluate` method the declaration emits takes the same type parameters.
public class TagDeclaration : Declaration
{
    public TagDeclaration(string name, List<string> typeParameters, string parameterName, TypeName baseType,
        AstNode condition)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(TypeParameters), typeParameters);
        Properties.Set(nameof(ParameterName), parameterName);
        Children.Add(baseType);
        Children.Add(condition);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));

    public List<string> TypeParameters => Properties.GetOrThrow<List<string>>(nameof(TypeParameters));

    public string ParameterName => Properties.GetOrThrow<string>(nameof(ParameterName));

    public TypeName BaseType => (TypeName)Children[0];

    public AstNode Condition => Children[1];
}
