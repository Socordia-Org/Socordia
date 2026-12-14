using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST;

public class Annotation : AstNode
{
    public Annotation(TypeName name, IEnumerable<AstNode> args)
    {
        Properties.Set(nameof(Name), name);
        Children.Add(args);
    }

    public TypeName Name => Properties.GetOrThrow<TypeName>(nameof(Name));

    // The name as it is written, without a namespace: the last segment of `@System.Foo` is `Foo`.
    public string? SimpleName =>
        Name is QualifiedTypeName { Children.Count: > 0 } qualified ? qualified.Type.ToString() : Name.ToString();

    // Whether the annotation names that attribute. A declaration writes the short form (`@Serializable`), while the
    // attribute in the metadata carries the suffix (`SerializableAttribute`); both name the same attribute.
    public bool Is(string attributeName) =>
        string.Equals(SimpleName, attributeName, StringComparison.Ordinal)
        || string.Equals(SimpleName, attributeName + "Attribute", StringComparison.Ordinal);
}