using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.LSP.Core;
using System.Collections.Immutable;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Resolves a type name written in source to its Cilica type description. This is the single binder for written type
/// names: the compiler's type resolution and the shared semantic model both go through it, so they agree on scope,
/// aliases, generic defaults, units and tags. A plain name only names a .NET type: a unit is named with <c>unit</c>, and
/// a tag is written in front of a type.
/// </summary>
public static class TypeNameBinder
{
    /// <summary>
    /// Resolves a written type name, or returns <see langword="null"/> when it cannot be resolved. Errors for a missing
    /// or malformed name are reported on the supplied nodes by the context and the binder itself.
    /// </summary>
    /// <param name="node">The type name to resolve.</param>
    /// <param name="context">The compilation hooks the resolution runs with.</param>
    public static TypeDesc? Resolve(TypeName node, TypeNameBinderContext context) =>
        Resolve(node, context, context.ReportNode);

    private static TypeDesc? Resolve(TypeName node, TypeNameBinderContext context, AstNode? reportNode)
    {
        var containingType = context.ContainingType;
        var module = context.Module;
        var lookupNode = context.LookupNode;
        var methodParams = context.MethodParams;

        if (node is TaggedTypeName tagged)
        {
            var baseType = Resolve(tagged.BaseType, context, reportNode);
            if (baseType is not null && !tagged.Errors.Any())
            {
                context.ValidateTags(tagged, baseType);
            }

            return baseType;
        }

        if (node is UnitTypeName unitTypeName)
        {
            // The declared unit (`unit cm` is `Cm`) or the one the prefix pass built (`unit kW` is `KiloWatt`).
            var unitType = ResolveName(unitTypeName.Unit, context, reportNode, allowUnits: true) as TypeDef
                           ?? UnitTypes.FindPrefixedUnit(unitTypeName.WrittenUnit,
                               name => TypeLookup.Find(module, context.ContainingNamespace, name,
                                   context.VisibleNamespaces))
                           ?? context.FindUnitGroup(unitTypeName.WrittenUnit);
            if (unitType == null)
            {
                // Without an error here a typo such as `unit kmm` would produce no diagnostic at all.
                if (!unitTypeName.Errors.Any())
                    unitTypeName.AddError($"Unit '{unitTypeName.WrittenUnit}' is not defined");
                return null;
            }

            if (!UnitTypes.IsUnitType(unitType))
            {
                unitTypeName.AddError("Type is not a unit type");
                return null;
            }

            return unitType;
        }

        if (node is GenericTypeName generic)
        {
            return ResolveGenericType(generic, context, reportNode ?? node, argument => Resolve(argument, context, reportNode));
        }

        // `(T1, T2)` is the BCL's `ValueTuple<T1, T2>`, the same type C# uses for tuples. The runtime defines it up to 8
        // elements, so a larger tuple has no type.
        if (node is TupleTypeName tuple)
        {
            var count = tuple.Elements.Count();
            if (count > 8)
            {
                tuple.AddError($"A tuple can hold up to 8 values, but this one has {count}");
                return null;
            }

            var definition = FindGenericTypeDefinition(module, lookupNode, context, "System", $"ValueTuple`{count}");
            if (definition is null)
            {
                return null;
            }

            var elements = tuple.Elements.Select(element => Resolve(element, context, reportNode)).ToList();
            if (elements.Any(element => element is null))
            {
                return null;
            }

            return definition.GetSpec([.. elements!]);
        }

        if (node is SimpleTypeName id)
        {
            return ResolveName(id, context, reportNode, allowUnits: false);
        }
        else if (node is QualifiedTypeName qname)
        {
            if (qname.Type is SimpleTypeName simple)
            {
                // `Outer.Inner` names a type nested in `Outer` when the prefix is a type, otherwise a namespace.
                if (TypeLookup.Find(module, @namespace: null, qname.Namespace, context.VisibleNamespaces)
                        is TypeDef outer
                    && outer.FindNestedType(simple.Name) is { } nested)
                {
                    return nested;
                }

                var qualified = TypeLookup.FindQualified(module, qname.Namespace, simple.Name, qname.ToString());

                return qualified is TypeDef found && IsUnitOrTag(found) ? null : qualified;
            }
        }
        else if (node is DisjunctionTypeName disjunction)
        {
            return context.CreateDisjunction(disjunction, member => Resolve(member, context, reportNode));
        }
        else if (node is ArrayTypeName arr)
        {
            var elementType = Resolve(arr.ElementType, context, reportNode);
            if (elementType == null)
            {
                return null;
            }

            // `T[]` is an immutable array by default; `mut T[]` is a mutable CLR array. `T[,]` and higher need an
            // explicit rank and stay CLR multidimensional arrays.
            if (arr.Dimensions == 1)
            {
                if (arr.IsMutable)
                {
                    return elementType.CreateArray();
                }

                var immutable = ConversionRules.ImmutableArrayOf(elementType, module);
                if (immutable is null)
                {
                    reportNode?.AddError("Immutable array type 'System.Collections.Immutable.ImmutableArray<T>' is not available");
                    return null;
                }

                return immutable;
            }

            return new MDArrayType(elementType, arr.Dimensions,
                ImmutableArray<int>.Empty, ImmutableArray<int>.Empty, ImmutableArray<TypeModifier>.Empty);
        }
        else if (node is PointerTypeName ptr)
        {
            var type = Resolve(ptr.Type, context, reportNode);
            if (type != null)
            {
                return ptr.Kind switch
                {
                    PointerKind.Transient => type.CreatePointer(),
                    PointerKind.Reference => type.CreateByref(),
                    _ => throw new InvalidOperationException("Invalid pointerkind")
                };
            }
        }

        return null;
    }

    // Resolves a single name. `allowUnits` is set for the name after `unit`, the only place a unit or a unit group is
    // found. Everywhere else a unit or tag type does not take the name, so `A` stays free for a type parameter.
    private static TypeDesc? ResolveName(SimpleTypeName id, TypeNameBinderContext context, AstNode? reportNode,
        bool allowUnits)
    {
        var containingType = context.ContainingType;
        var module = context.Module;

        if (context.ResolveTypeAlias(id.Name) is { } alias)
        {
            return alias is SimpleTypeName aliased
                ? ResolveName(aliased, context, reportNode, allowUnits)
                : Resolve(alias, context, reportNode);
        }

        if (context.TryGetPrimitiveType(id.Name, out var primitiveType))
        {
            return primitiveType;
        }

        // A method's own type parameter is in scope in its signature and body. It shadows a type parameter with
        // the same name, the way C# resolves it.
        if (context.MethodParams?.FirstOrDefault(parameter => parameter.Name == id.Name) is { } methodParameter)
        {
            return methodParameter;
        }

        // A type parameter of a generic class or struct is in scope for its fields, members and bodies.
        if (containingType?.GenericParams.FirstOrDefault(parameter => parameter.Name == id.Name) is { } typeParameter)
        {
            return typeParameter;
        }

        // Type names are stored with their PascalCase form, the same way the shared lookup normalizes them. Units
        // and aliases are written lowercase, so a recursive alias such as `mass` -> `g` reaches `G`.
        var lookupName = TypeNameSyntax.NormalizeName(id.Name);

        // A type nested in the containing type shadows a type of the module with the same name, as C# resolves it.
        if (containingType?.FindNestedType(lookupName) is { } nestedInContaining)
        {
            return nestedInContaining;
        }

        var type = TypeLookup.Find(module, context.ContainingNamespace, lookupName, context.VisibleNamespaces);
        if (type != null && (allowUnits || !IsUnitOrTag(type)))
        {
            return type;
        }

        // A unit group stands for its base unit: `unit mass`.
        if (allowUnits && context.FindUnitGroup(id.Name) is { } group)
        {
            return group;
        }

        if (containingType is not null && containingType.Name == id.Name)
        {
            return containingType;
        }

        return null;
    }

    private static bool IsUnitOrTag(TypeDef type) =>
        UnitTypes.IsUnitType(type) || type.GetCustomAttribs().Any(attribute =>
            attribute.Type is { Namespace: "Socordia.Core.CompilerService", Name: "TagAttribute" });

    /// <summary>
    /// Finds a generic definition by its metadata name, looking in the written namespace or the visible namespaces.
    /// </summary>
    /// <param name="module">The module to search.</param>
    /// <param name="lookupNode">The node that decides the document namespace.</param>
    /// <param name="context">The resolution context.</param>
    /// <param name="namespace">The written namespace, empty when none was written.</param>
    /// <param name="name">The metadata name including the arity suffix.</param>
    public static TypeDef? FindGenericTypeDefinition(ModuleDef module, AstNode lookupNode,
        TypeNameBinderContext context, string @namespace, string name) =>
        TypeLookup.FindGeneric(module, @namespace, name, context.RootNamespace, ModuleNames.Of(lookupNode),
            context.VisibleNamespaces);

    // Instantiates a generic type of the runtime or a reference: `List<string>` looks up `List`1` and asks the
    // definition for the spec with the resolved arguments. The arguments are substituted in the members by Cilica.
    private static bool IsDelegate(TypeDesc type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is TypeDefOrSpec { Namespace: "System", Name: "MulticastDelegate" })
            {
                return true;
            }
        }

        return false;
    }

    private static TypeDesc? ResolveGenericType(GenericTypeName node, TypeNameBinderContext context,
        AstNode reportNode, Func<TypeName, TypeDesc?> resolveArgument)
    {
        var module = context.Module;
        var name = TypeNameSyntax.NormalizeName(node.Name);
        var definition = FindGenericTypeWithDefaults(context, node, name);

        if (definition is null)
        {
            return null;
        }

        var arguments = ImmutableArray.CreateBuilder<TypeDesc>(definition.GenericParams.Length);

        foreach (var argument in node.GenericArguments)
        {
            var resolved = resolveArgument(argument);
            if (resolved is null)
            {
                return null;
            }

            arguments.Add(resolved);
        }

        // A type parameter the call leaves out takes its default, which may name an earlier parameter. The earlier
        // parameters are already resolved, so the default is resolved with them in place.
        for (var index = arguments.Count; index < definition.GenericParams.Length; index++)
        {
            var defaultType = DefaultTypeArgument(definition, index, arguments, context);
            if (defaultType is null)
            {
                reportNode.AddError($"Generic type '{node.QualifiedName}' needs " +
                                    $"{definition.GenericParams.Length} type argument(s); " +
                                    $"'{definition.GenericParams[index].Name}' has no default");
                return null;
            }

            arguments.Add(defaultType);
        }

        // `Expression<T>` for a type that is not a delegate is the short form of `Expression<Func<T>>`.
        if (definition is { Namespace: "System.Linq.Expressions", Name: "Expression`1" }
            && arguments[0] is not GenericParamType && !IsDelegate(arguments[0]))
        {
            arguments[0] = module.Resolver.Import(typeof(Func<>)).GetSpec([arguments[0]]);
        }

        var resolvedArguments = arguments.ToImmutable();
        context.ScheduleGenericConstraintCheck(definition, resolvedArguments, reportNode);

        try
        {
            return definition.GetSpec(resolvedArguments);
        }
        catch (Exception ex)
        {
            node.AddError($"Generic type '{node.QualifiedName}' cannot be instantiated: {ex.Message}");
            return null;
        }
    }

    // The definition with the written name whose arity is the number of type arguments given, or the number of arguments
    // plus the defaults that fill the rest. A definition with fewer parameters than arguments does not match.
    private static TypeDef? FindGenericTypeWithDefaults(TypeNameBinderContext context, GenericTypeName node,
        string name)
    {
        var given = node.GenericArguments.Count;
        var matches = new List<TypeDef>();

        for (var arity = given; arity <= 16; arity++)
        {
            var definition = FindGenericTypeDefinition(context.Module, context.LookupNode, context, node.Namespace,
                $"{name}`{arity}");
            if (definition is null || definition.GenericParams.Length != arity)
            {
                continue;
            }

            // Only the parameters after the given ones may be left out, and each of them needs a default.
            var missing = Enumerable.Range(given, arity - given);
            if (missing.All(index => TypeParameterDefaults.AttributeText(definition, index) is not null))
            {
                matches.Add(definition);
            }
        }

        // Without a match the written arguments name the definition exactly, as before, so the caller reports a missing
        // definition or a missing required argument in the usual way.
        if (matches.Count == 0)
        {
            return FindGenericTypeDefinition(context.Module, context.LookupNode, context, node.Namespace,
                $"{name}`{given}");
        }

        // Two arities that both fit the written arguments make the written type ambiguous.
        if (matches.Count > 1)
        {
            node.AddError($"Generic type '{node.QualifiedName}' matches more than one definition; " +
                          "write all type arguments");
            return null;
        }

        return matches[0];
    }

    // Resolves the default of a missing type parameter from the text in its attribute. A default that names an earlier
    // parameter takes that parameter's argument.
    private static TypeDesc? DefaultTypeArgument(TypeDef definition, int index, IReadOnlyList<TypeDesc> arguments,
        TypeNameBinderContext context)
    {
        var text = TypeParameterDefaults.AttributeText(definition, index);
        if (text is null)
        {
            return null;
        }

        return ResolveDefaultText(text, definition.GenericParams.Select(p => p.Name).ToList(), arguments, context,
            definition.Namespace);
    }

    /// <summary>
    /// Resolves the default text of a type parameter. A default that names an earlier parameter takes that parameter's
    /// argument. Only a plain name such as <c>string</c> is supported otherwise, since the metadata carries the name as
    /// text.
    /// </summary>
    /// <param name="text">The text stored in the type parameter's default attribute.</param>
    /// <param name="parameterNames">The names of all type parameters, in declaration order.</param>
    /// <param name="arguments">The arguments resolved so far.</param>
    /// <param name="context">The resolution context.</param>
    /// <param name="namespace">The namespace the default name is looked up in.</param>
    public static TypeDesc? ResolveDefaultText(string text, IReadOnlyList<string> parameterNames,
        IReadOnlyList<TypeDesc> arguments, TypeNameBinderContext context, string? @namespace) =>
        ResolveDefaultText(text, parameterNames, arguments, context.Module, @namespace, context.VisibleNamespaces,
            name => context.TryGetPrimitiveType(name, out var type) ? type : null);

    /// <summary>
    /// Resolves the default text of a type parameter against explicit lookup hooks, for a caller that has no full
    /// resolution context at hand.
    /// </summary>
    /// <param name="text">The text stored in the type parameter's default attribute.</param>
    /// <param name="parameterNames">The names of all type parameters, in declaration order.</param>
    /// <param name="arguments">The arguments resolved so far.</param>
    /// <param name="module">The module to search.</param>
    /// <param name="namespace">The namespace the default name is looked up in.</param>
    /// <param name="visibleNamespaces">The namespaces reachable at the lookup point.</param>
    /// <param name="resolvePrimitive">Resolves a primitive type name, or returns <see langword="null"/>.</param>
    public static TypeDesc? ResolveDefaultText(string text, IReadOnlyList<string> parameterNames,
        IReadOnlyList<TypeDesc> arguments, ModuleDef module, string? @namespace,
        IEnumerable<string> visibleNamespaces, Func<string, TypeDesc?> resolvePrimitive)
    {
        for (var earlier = 0; earlier < arguments.Count && earlier < parameterNames.Count; earlier++)
        {
            if (parameterNames[earlier] == text)
            {
                return arguments[earlier];
            }
        }

        if (resolvePrimitive(text) is { } primitive)
        {
            return primitive;
        }

        var name = TypeNameSyntax.NormalizeName(text);

        return TypeLookup.Find(module, @namespace, name, visibleNamespaces);
    }
}
