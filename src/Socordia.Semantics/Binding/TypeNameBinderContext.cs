using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;
using System.Collections.Immutable;

namespace Socordia.Semantics.Binding;

/// <summary>
/// The hooks a <see cref="TypeNameBinder"/> needs from the compilation that asks it to resolve a written type name.
/// The semantic model and the compiler derive a context so both run the same binder over the same declarations.
/// </summary>
public abstract class TypeNameBinderContext
{
    /// <summary>
    /// The module the name is resolved in.
    /// </summary>
    public abstract ModuleDef Module { get; }

    /// <summary>
    /// The type whose declaration contains the use, which contributes its type parameters and namespace, or
    /// <see langword="null"/> when the name is resolved outside a type declaration.
    /// </summary>
    public abstract TypeDef? ContainingType { get; }

    /// <summary>
    /// The namespace of the lookup point, when there is one. Defaults to the namespace of
    /// <see cref="ContainingType"/>.
    /// </summary>
    public virtual string? ContainingNamespace => ContainingType?.Namespace;

    /// <summary>
    /// The node the lookup starts from; its document and position decide the visible namespaces and imports.
    /// </summary>
    public abstract AstNode LookupNode { get; }

    /// <summary>
    /// The node errors about the resolved name are reported on, or <see langword="null"/> when errors go on the name
    /// node itself.
    /// </summary>
    public virtual AstNode? ReportNode => null;

    /// <summary>
    /// The type parameters of the enclosing generic method, when the use is inside one.
    /// </summary>
    public virtual IReadOnlyList<GenericParamType>? MethodParams => null;

    /// <summary>
    /// The root namespace of the compilation.
    /// </summary>
    public abstract string RootNamespace { get; }

    /// <summary>
    /// The namespaces a name at <see cref="LookupNode"/> can reach: its document's imports and the references.
    /// </summary>
    public abstract IEnumerable<string> VisibleNamespaces { get; }

    /// <summary>
    /// Reads a type alias declared in the scope enclosing <see cref="LookupNode"/>.
    /// </summary>
    /// <param name="name">The alias name as written.</param>
    public virtual TypeName? ResolveTypeAlias(string name) => null;

    /// <summary>
    /// Resolves a primitive or runtime primitive type name.
    /// </summary>
    /// <param name="name">The written type name.</param>
    /// <param name="type">The resolved type when the name denotes one.</param>
    public abstract bool TryGetPrimitiveType(string name, out TypeDesc? type);

    /// <summary>
    /// Creates or finds the anonymous union type for a disjunction type name.
    /// </summary>
    /// <param name="node">The disjunction type name.</param>
    /// <param name="resolveMember">Resolves one member type name.</param>
    public virtual TypeDesc? CreateDisjunction(DisjunctionTypeName node, Func<TypeName, TypeDesc?> resolveMember) =>
        null;

    /// <summary>
    /// Checks the tags written on a tagged type name against the base type and reports errors on the name.
    /// </summary>
    /// <param name="node">The tagged type name.</param>
    /// <param name="baseType">The resolved base type.</param>
    public virtual void ValidateTags(TaggedTypeName node, TypeDesc baseType)
    {
    }

    /// <summary>
    /// Finds the unit type that a unit group name stands for.
    /// </summary>
    /// <param name="groupName">The group name as written.</param>
    public virtual TypeDef? FindUnitGroup(string groupName) => null;

    /// <summary>
    /// Queues the constraint check of a generic definition that was instantiated with these arguments.
    /// </summary>
    /// <param name="definition">The generic definition.</param>
    /// <param name="arguments">The resolved type arguments.</param>
    /// <param name="reportNode">The node errors for the instantiation are reported on.</param>
    public virtual void ScheduleGenericConstraintCheck(TypeDef definition, ImmutableArray<TypeDesc> arguments,
        AstNode reportNode)
    {
    }
}
