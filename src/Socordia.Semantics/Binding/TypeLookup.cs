using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;

namespace Socordia.Semantics.Binding;

// Looks a declared type up by name the way a type reference is resolved at a point in a document. Shared by the
// compiler and the semantic model, so both resolve a written name to the same declaration.
public static class TypeLookup
{
    // A type declared anywhere in the module, whatever its namespace.
    public static TypeDef? FindInModule(ModuleDef module, string name) =>
        module.TypeDefs.FirstOrDefault(type => type.Name == name);

    // A type of a referenced assembly, in a namespace the lookup point can see.
    public static TypeDef? FindInReferences(ModuleDef module, IEnumerable<string> visibleNamespaces, string name)
    {
        foreach (var ns in visibleNamespaces)
        {
            // FindType only searches the module being built; a referenced type is found through the resolver.
            if (module.Resolver.FindType($"{ns}.{name}") is TypeDef type)
                return type;
        }

        return null;
    }

    // A simple name looked up at a point: in the given namespace of the module, then anywhere in the module, then in
    // the visible references.
    public static TypeDef? Find(ModuleDef module, string? @namespace, string name,
        IEnumerable<string> visibleNamespaces) =>
        (@namespace is null ? null : module.FindType(@namespace, name))
        ?? FindInModule(module, name)
        ?? FindInReferences(module, visibleNamespaces, name);

    // A simple name whose reference carries no namespace: in the root namespace, in the namespace the document
    // declares, anywhere in the module, then in the visible references.
    public static TypeDef? FindSimple(ModuleDef module, string rootNamespace, string? documentNamespace,
        string name, IEnumerable<string> visibleNamespaces) =>
        module.FindType(rootNamespace, name)
        ?? (documentNamespace is null ? null : module.FindType(documentNamespace, name))
        ?? FindInModule(module, name)
        ?? FindInReferences(module, visibleNamespaces, name);

    // A qualified name: a type of the written namespace in the module, or a type the resolver finds under the
    // qualified name.
    public static TypeDesc? FindQualified(ModuleDef module, string @namespace, string name, string qualifiedName) =>
        module.FindType(@namespace, name) ?? module.Resolver.FindType(qualifiedName);

    // A fully qualified metadata name (`System.Console`): a type of the written namespace in the module, or a
    // referenced type found under the full name.
    public static TypeDef? FindQualifiedName(ModuleDef module, string qualifiedName)
    {
        var (name, prefix) = NameText.SplitLastSegment(qualifiedName);
        if (prefix is null || name.Length == 0)
            return null;

        return FindQualified(module, prefix, name, qualifiedName) as TypeDef;
    }

    // A generic definition looked up by its metadata name (`Box`1`): a qualified name resolves in that namespace of
    // the module or the references, a plain name uses the simple-name lookup rules at the point.
    public static TypeDef? FindGeneric(ModuleDef module, string @namespace, string name, string rootNamespace,
        string? documentNamespace, IEnumerable<string> visibleNamespaces) =>
        @namespace.Length > 0
            ? FindInNamespace(module, @namespace, name)
            : FindSimple(module, rootNamespace, documentNamespace, name, visibleNamespaces);

    // A type of the module in the requested namespace, or a referenced type under that namespace.
    public static TypeDef? FindInNamespace(ModuleDef module, string @namespace, string name) =>
        module.FindType(@namespace, name)
        ?? module.Resolver.FindType($"{@namespace}.{name}") as TypeDef;
}
