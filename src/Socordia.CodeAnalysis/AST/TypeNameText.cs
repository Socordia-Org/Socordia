using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST;

// Reads the declaration a type reference points at and its namespace, independent of how the reference is qualified.
public static class TypeNameText
{
    // The simple declaration name a type reference points at, dropping qualifiers and generic arguments.
    public static string? SimpleName(TypeName? type) => type switch
    {
        QualifiedTypeName qualified => SimpleName(qualified.Type),
        GenericTypeName generic => generic.Name,
        SimpleTypeName simple => simple.Name,
        _ => null
    };

    // The simple name, or the written text when the reference is a composed type the lookup above does not name.
    public static string SimpleNameOrText(TypeName type) =>
        SimpleName(type) ?? type.ToString() ?? string.Empty;

    public static IReadOnlyList<TypeName> GenericArguments(TypeName type) => type switch
    {
        GenericTypeName generic => generic.GenericArguments,
        QualifiedTypeName qualified => GenericArguments(qualified.Type),
        _ => []
    };

    public static string? NamespaceOf(TypeName type) => type switch
    {
        QualifiedTypeName qualified when qualified.Namespace.Length > 0 => qualified.Namespace,
        GenericTypeName generic when generic.Namespace.Length > 0 => generic.Namespace,
        _ => null
    };
}
