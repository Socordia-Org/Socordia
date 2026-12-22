using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.AST.TypeNames;

public class GenericTypeName : SimpleTypeName
{
    public GenericTypeName(string name, List<TypeName> genericArguments)
        : this(string.Empty, name, genericArguments)
    {
    }

    public GenericTypeName(string @namespace, string name, List<TypeName> genericArguments) : base(name)
    {
        Properties.Set(nameof(Namespace), @namespace);
        Properties.Set(nameof(GenericArguments), genericArguments);

        foreach (var genericArgument in genericArguments)
        {
            Children.Add(genericArgument);
        }
    }

    public string Namespace => Properties.GetOrThrow<string>(nameof(Namespace));

    public string QualifiedName => NameText.Qualify(Namespace, Name);

    public List<TypeName> GenericArguments => Properties.GetOrThrow<List<TypeName>>(nameof(GenericArguments));

    public override string ToString() => $"{QualifiedName}<{string.Join(", ", GenericArguments)}>";
}