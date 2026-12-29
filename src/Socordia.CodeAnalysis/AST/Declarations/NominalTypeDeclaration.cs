using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

// `nominal type CustomerId = i64;` declares a value type with a read-only `Value` of the base type. It is a distinct type,
// not an alias of the base.
public class NominalTypeDeclaration : Declaration
{
    public NominalTypeDeclaration(string name, TypeName baseType)
    {
        Properties.Set(nameof(Name), name);
        Children.Add(baseType);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public TypeName BaseType => (TypeName)Children.First;
}
