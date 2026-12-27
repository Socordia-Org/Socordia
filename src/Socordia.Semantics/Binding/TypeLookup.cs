using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Looks a declared type up by name the way a type reference is resolved at a point in a document. Shared by the
/// compiler and the semantic model, so both resolve a written name to the same declaration.
/// </summary>
public static class TypeLookup
{
    /// <summary>
    /// Finds a type declared anywhere in the module, whatever its namespace.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="name">The simple type name.</param>
    public static TypeDef? FindInModule(ModuleDef module, string name) =>
        module.TypeDefs.FirstOrDefault(type => type.Name == name && !IsMixin(type));

    // A mixin is emitted as a type carrying MixinAttribute, so it stays findable by tools. It is not a type a name can
    // refer to, so the lookup skips it.
    private static bool IsMixin(TypeDef type) =>
        type.GetCustomAttribs(false).Any(attribute => attribute.Type is { Name: "MixinAttribute" });

    /// <summary>
    /// Finds a type of a referenced assembly in a namespace the lookup point can see.
    /// </summary>
    /// <param name="module">The module that references the assembly.</param>
    /// <param name="visibleNamespaces">The namespaces visible at the lookup point.</param>
    /// <param name="name">The simple type name.</param>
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

    /// <summary>
    /// Looks a simple name up at a point: in the given namespace of the module, then anywhere in the module, then in
    /// the visible references.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="namespace">The namespace of the lookup point, when there is one.</param>
    /// <param name="name">The simple type name.</param>
    /// <param name="visibleNamespaces">The namespaces visible at the lookup point.</param>
    public static TypeDef? Find(ModuleDef module, string? @namespace, string name,
        IEnumerable<string> visibleNamespaces) =>
        (@namespace is null ? null : module.FindType(@namespace, name))
        ?? FindInModule(module, name)
        ?? FindInReferences(module, visibleNamespaces, name);

    /// <summary>
    /// Looks a simple name whose reference carries no namespace up: in the root namespace, in the namespace the
    /// document declares, anywhere in the module, then in the visible references.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="rootNamespace">The root namespace of the module.</param>
    /// <param name="documentNamespace">The namespace the document declares, when it declares one.</param>
    /// <param name="name">The simple type name.</param>
    /// <param name="visibleNamespaces">The namespaces visible at the lookup point.</param>
    public static TypeDef? FindSimple(ModuleDef module, string rootNamespace, string? documentNamespace,
        string name, IEnumerable<string> visibleNamespaces) =>
        module.FindType(rootNamespace, name)
        ?? (documentNamespace is null ? null : module.FindType(documentNamespace, name))
        ?? FindInModule(module, name)
        ?? FindInReferences(module, visibleNamespaces, name);

    /// <summary>
    /// Looks a qualified name up: a type of the written namespace in the module, or a type the resolver finds under
    /// the qualified name.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="namespace">The namespace part of the written name.</param>
    /// <param name="name">The type name part of the written name.</param>
    /// <param name="qualifiedName">The full written name.</param>
    public static TypeDesc? FindQualified(ModuleDef module, string @namespace, string name, string qualifiedName) =>
        module.FindType(@namespace, name) ?? module.Resolver.FindType(qualifiedName);

    /// <summary>
    /// Looks a fully qualified metadata name (<c>System.Console</c>) up: a type of the written namespace in the
    /// module, or a referenced type found under the full name.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="qualifiedName">The fully qualified type name.</param>
    public static TypeDef? FindQualifiedName(ModuleDef module, string qualifiedName)
    {
        var (name, prefix) = NameText.SplitLastSegment(qualifiedName);
        if (prefix is null || name.Length == 0)
            return null;

        return FindQualified(module, prefix, name, qualifiedName) as TypeDef;
    }

    /// <summary>
    /// Looks a generic definition up by its metadata name (<c>Box`1</c>): a qualified name resolves in that namespace
    /// of the module or the references, a plain name uses the simple-name lookup rules at the point.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="namespace">The namespace part of the written name, or an empty string.</param>
    /// <param name="name">The metadata type name including its arity.</param>
    /// <param name="rootNamespace">The root namespace of the module.</param>
    /// <param name="documentNamespace">The namespace the document declares, when it declares one.</param>
    /// <param name="visibleNamespaces">The namespaces visible at the lookup point.</param>
    public static TypeDef? FindGeneric(ModuleDef module, string @namespace, string name, string rootNamespace,
        string? documentNamespace, IEnumerable<string> visibleNamespaces) =>
        @namespace.Length > 0
            ? FindInNamespace(module, @namespace, name)
            : FindSimple(module, rootNamespace, documentNamespace, name, visibleNamespaces);

    /// <summary>
    /// Finds a type of the module in the requested namespace, or a referenced type under that namespace.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="namespace">The namespace to look in.</param>
    /// <param name="name">The simple type name.</param>
    public static TypeDef? FindInNamespace(ModuleDef module, string @namespace, string name) =>
        module.FindType(@namespace, name)
        ?? module.Resolver.FindType($"{@namespace}.{name}") as TypeDef;
}
