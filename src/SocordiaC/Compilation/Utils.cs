using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using System.Collections.Immutable;
using System.Reflection;
using System.Text;

namespace SocordiaC.Compilation;

public static partial class Utils
{
    // The primitive type names of the language. `TypeDeducer` carries the same table for its own lookups, so the two
    // cannot drift apart any more: `u8`, `u16`, `u32` and `u64` were missing here, and `i8` was mapped to `Byte`.
    private static System.Collections.Immutable.ImmutableDictionary<string, PrimType> Primities => TypeDeducer.TypenameTable;

    // Primitive names whose type is a struct of the runtime rather than a `PrimType`. `decimal` is written like the
    // others (`let price: decimal = 1.5m;`), but `System.Decimal` carries its own arithmetic, so the compiler maps the
    // name to the runtime type instead of inventing a `PrimType` the backend does not know.
    public static readonly System.Collections.Immutable.ImmutableDictionary<string, string> RuntimePrimities =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decimal"] = "System.Decimal"
        }.ToImmutableDictionary();

    public static TypeDesc? GetTypeFromNode(TypeName node, TypeDef containingType) =>
        GetTypeFromNode(node, containingType, node);

    public static TypeDesc? GetTypeFromNode(TypeName node, TypeDef containingType, AstNode lookupNode) =>
        GetTypeFromNode(node, containingType, lookupNode, null);

    public static TypeDesc? GetTypeFromNode(TypeName node, TypeDef containingType, AstNode lookupNode,
        IReadOnlyList<GenericParamType>? methodParams)
    {
        var resolvedType = GetTypeFromNodeImpl(node, containingType, lookupNode, null, methodParams);

        // A unit name that is not declared has no type to fall back to, so it is reported as the unit it was written as.
        if (resolvedType == null && node is UnitTypeName unknownUnit && !unknownUnit.Errors.Any())
        {
            unknownUnit.AddError($"Unit '{unknownUnit.WrittenUnit}' is not defined");
        }
        else if (resolvedType == null && !node.Errors.Any())
        {
            var displayName = node is GenericTypeName generic
                ? $"{generic.QualifiedName}<{string.Join(", ", generic.GenericArguments)}>"
                : node.ToString();
            node.AddError($"Type '{displayName}' not found");
        }

        return resolvedType ?? PrimType.Void;
    }

    // The same lookup without reporting a miss, for a place that only tries to read the left side as a type.
    public static TypeDesc? TryGetTypeFromNode(TypeName node, TypeDef containingType) =>
        GetTypeFromNodeImpl(node, containingType, node);

    public static TypeDesc? TryGetTypeFromNode(TypeName node, TypeDef containingType, AstNode lookupNode) =>
        GetTypeFromNodeImpl(node, containingType, lookupNode);

    public static TypeDesc? TryGetTypeFromNode(TypeName node, TypeDef containingType, AstNode lookupNode,
        AstNode reportNode) =>
        GetTypeFromNodeImpl(node, containingType, lookupNode, reportNode);

    public static TypeDesc? TryGetTypeFromNode(TypeName node, TypeDef containingType, AstNode lookupNode,
        AstNode reportNode, IReadOnlyList<GenericParamType>? methodParams) =>
        GetTypeFromNodeImpl(node, containingType, lookupNode, reportNode, methodParams);

    // An expression that names a type: plainly (`Box`), qualified (`Lib.Box`) or a primitive (`i32`). Used where a name
    // is read as a type instead of a value, by `Type::member(...)` and by `T[n]`.
    public static TypeDesc? ResolveTypeName(AstNode node, BodyCompilation compilation)
    {
        var name = TypeNameOf(node);

        if (name is null)
        {
            return null;
        }

        if (name is SimpleTypeName simple && name is not GenericTypeName
            && TypeDeducer.TypenameTable.TryGetValue(simple.Name, out var primitive))
        {
            return primitive;
        }

        var containing = compilation.Builder.Method.Definition.DeclaringType;
        var resolved = TryGetTypeFromNode(name, containing, node, node, compilation.Method.GenericParams);

        // `Box::new(...)` with a `Box` from a referenced library: the name built from the expression has no document
        // of its own, so the imports are asked through the expression's node.
        if (resolved is null && name is SimpleTypeName simpleName && name is not GenericTypeName
            && FindInReferences(containing.Module, node, simpleName.Name) is { } fromReferences)
        {
            return fromReferences;
        }

        return resolved;
    }

    // A type name read from an expression, for the places that need the name rather than the resolved type.
    public static TypeName? TypeNameOf(AstNode node) => node switch
    {
        GenericTypeName generic => generic,
        Identifier identifier => new SimpleTypeName(identifier.Name),
        BinaryOperatorExpression { Operator: "." } qualified => new QualifiedTypeName(qualified),
        _ => null
    };

    internal static TypeDesc? GetTypeFromNodeImpl(TypeName node, TypeDef containingType, AstNode? lookupNode = null,
        AstNode? reportNode = null, IReadOnlyList<GenericParamType>? methodParams = null)
    {
        lookupNode ??= node;
        methodParams ??= MethodGenericParamsOf(lookupNode);

        if (node is TaggedTypeName tagged)
        {
            var baseType = GetTypeFromNodeImpl(tagged.BaseType, containingType, lookupNode, reportNode, methodParams);
            if (baseType is not null && !tagged.Errors.Any())
            {
                ValidateTags(tagged, baseType, containingType);
            }

            return baseType;
        }

        if (node is UnitTypeName unitTypeName)
        {
            // The declared unit (`unit cm` is `Cm`) or the one the prefix pass built (`unit kW` is `KiloWatt`).
            var unitType = GetTypeFromNodeImpl(unitTypeName.Unit, containingType, lookupNode, reportNode,
                methodParams) as TypeDef
                           ?? FindPrefixedUnit(unitTypeName, unitTypeName.WrittenUnit,
                               name => containingType.Module.FindType(containingType.Namespace, name)
                                       ?? FindInModuleByName(containingType.Module, name)
                                       ?? FindInReferences(containingType.Module, lookupNode, name))
                           ?? FindUnitGroup(containingType.Module, lookupNode, unitTypeName.WrittenUnit);
            if (unitType == null)
            {
                // Without an error here a typo such as `unit kmm` would produce no diagnostic at all.
                if (!unitTypeName.Errors.Any())
                    unitTypeName.AddError($"Unit '{unitTypeName.WrittenUnit}' is not defined");
                return null;
            }

            if (!unitType.IsUnitType())
            {
                unitTypeName.AddError("Type is not a unit type");
                return null;
            }

            return unitType;
        }

        if (node is GenericTypeName generic)
        {
            return ResolveGenericType(generic, containingType.Module, lookupNode, reportNode ?? node,
                argument => GetTypeFromNodeImpl(argument, containingType, lookupNode, reportNode, methodParams));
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

            var definition = FindGenericTypeDefinition(containingType.Module, lookupNode, "System",
                $"ValueTuple`{count}");
            if (definition is null)
            {
                return null;
            }

            var elements = tuple.Elements
                .Select(element => GetTypeFromNodeImpl(element, containingType, lookupNode, reportNode, methodParams))
                .ToList();
            if (elements.Any(element => element is null))
            {
                return null;
            }

            return definition.GetSpec([.. elements!]);
        }

        if (node is SimpleTypeName id)
        {
            var rootTag = (lookupNode ?? node).Root.Tag as Scope;
            if (rootTag is not null && rootTag!.TryGetTypeAlias(id.Name, out var alias))
            {
                return GetTypeFromNodeImpl(alias!, containingType, lookupNode, reportNode, methodParams);
            }

            if (Primities.TryGetValue(id.Name, out var prim))
            {
                return prim;
            }

            // A primitive the runtime declares as a struct has no `PrimType`: `decimal` is `System.Decimal`, and the
            // language writes it like any other primitive name.
            if (RuntimePrimities.TryGetValue(id.Name, out var runtimeName))
            {
                return containingType.Module.Resolver.FindType(runtimeName);
            }

            // A method's own type parameter is in scope in its signature and body. It shadows a type parameter with
            // the same name, the way C# resolves it.
            if (methodParams?.FirstOrDefault(parameter => parameter.Name == id.Name) is { } methodParameter)
            {
                return methodParameter;
            }

            // A type parameter of a generic class or struct is in scope for its fields, members and bodies.
            if (containingType.GenericParams.FirstOrDefault(parameter => parameter.Name == id.Name) is { } typeParameter)
            {
                return typeParameter;
            }

            // Type names are stored with their PascalCase form, the same way `FindSimpleType` looks them up. Units
            // and aliases are written lowercase, so a recursive alias such as `mass` -> `g` reaches `G`.
            var lookupName = ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(id.Name));
            var type = containingType.Module.FindType(containingType.Namespace, lookupName)
                       ?? FindInModuleByName(containingType.Module, lookupName)
                       ?? FindInReferences(containingType.Module, lookupNode, lookupName);
            if (type != null)
            {
                return type;
            }

            // A unit group name is a type of its own: `let m: mass` is the base unit of the group.
            if (FindUnitGroup(containingType.Module, lookupNode, id.Name) is { } group)
            {
                return group;
            }

            if (containingType.Name == id.Name)
            {
                return containingType;
            }
        }
        else if (node is QualifiedTypeName qname)
        {
            if (qname.Type is SimpleTypeName simple)
            {
                var type = containingType.Module.FindType(qname.Namespace, simple.Name);
                if (type != null)
                {
                    return type;
                }

                return containingType.Module.Resolver.FindType(qname.ToString());
            }
        }
        else if (node is DisjunctionTypeName disjunction)
        {
            return DisjunctionTypes.GetOrCreate(disjunction, containingType.Module);
        }
        else if (node is ArrayTypeName arr)
        {
            var elementType = GetTypeFromNodeImpl(arr.ElementType, containingType, lookupNode, reportNode,
                methodParams);
            if (elementType == null)
            {
                return null;
            }

            // `T[]` is a single-dimensional array; `T[,]` and higher need an explicit rank.
            return arr.Dimensions == 1
                ? elementType.CreateArray()
                : new MDArrayType(elementType, arr.Dimensions,
                    System.Collections.Immutable.ImmutableArray<int>.Empty,
                    System.Collections.Immutable.ImmutableArray<int>.Empty,
                    System.Collections.Immutable.ImmutableArray<TypeModifier>.Empty);
        }
        else if (node is PointerTypeName ptr)
        {
            var type = GetTypeFromNodeImpl(ptr.Type, containingType, lookupNode, reportNode, methodParams);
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

    private static void ValidateTags(TaggedTypeName tagged, TypeDesc baseType, TypeDef containingType)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tagName in tagged.Tags)
        {
            if (!seen.Add(tagName.Name))
            {
                tagged.AddError($"Duplicate tag '{tagName.Name}'");
                continue;
            }

            if (!TagTable.Exists(tagName.Name))
            {
                tagged.AddError($"Unknown tag '{tagName.Name}'");
                continue;
            }

            if (TagTable.Resolve(tagName.Name, baseType, containingType) is null)
            {
                tagged.AddError($"Tag '{tagName.Name}' does not apply to type '{baseType.Name}'");
            }
        }
    }

    private static IReadOnlyList<GenericParamType>? MethodGenericParamsOf(AstNode? node)
    {
        for (var current = node; current is not null;)
        {
            if (current is FunctionDefinition function && Mappings.Functions.TryGetValue(function, out var method)
                && method is { IsGeneric: true })
            {
                return method.GenericParams;
            }

            if (current is RootBlock)
            {
                break;
            }

            AstNode parent;
            try
            {
                parent = current.Parent;
            }
            catch (InvalidOperationException)
            {
                // A type name stored in a property list (base type, interface, type argument) has no parent chain.
                break;
            }

            current = parent;
        }

        return null;
    }

    // Instantiates a generic type of the runtime or a reference: `List<string>` looks up `List`1` and asks the
    // definition for the spec with the resolved arguments. The arguments are substituted in the members by Cilica.
    private static TypeDesc? ResolveGenericType(GenericTypeName node, ModuleDef module, AstNode lookupNode,
        AstNode reportNode, Func<TypeName, TypeDesc?> resolveArgument)
    {
        var name = ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(node.Name));
        var definition = FindGenericTypeWithDefaults(module, lookupNode, node, name);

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
            var defaultType = DefaultTypeArgument(definition, index, arguments, module, lookupNode, reportNode);
            if (defaultType is null)
            {
                reportNode.AddError($"Generic type '{node.QualifiedName}' needs {definition.GenericParams.Length} " +
                                    $"type argument(s); '{definition.GenericParams[index].Name}' has no default");
                return null;
            }

            arguments.Add(defaultType);
        }

        var resolvedArguments = arguments.ToImmutable();
        ScheduleGenericConstraintCheck(definition, resolvedArguments, reportNode);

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
    private static TypeDef? FindGenericTypeWithDefaults(ModuleDef module, AstNode lookupNode, GenericTypeName node,
        string name)
    {
        var given = node.GenericArguments.Count;
        var matches = new List<TypeDef>();

        for (var arity = given; arity <= 16; arity++)
        {
            var definition = FindGenericTypeDefinition(module, lookupNode, node.Namespace, $"{name}`{arity}");
            if (definition is null || definition.GenericParams.Length != arity)
            {
                continue;
            }

            // Only the parameters after the given ones may be left out, and each of them needs a default.
            var missing = Enumerable.Range(given, arity - given);
            if (missing.All(index => DefaultTypeAttribute(definition, index) is not null))
            {
                matches.Add(definition);
            }
        }

        // Without a match the written arguments name the definition exactly, as before, so the caller reports a missing
        // definition or a missing required argument in the usual way.
        if (matches.Count == 0)
        {
            return FindGenericTypeDefinition(module, lookupNode, node.Namespace, $"{name}`{given}");
        }

        // Two arities that both fit the written arguments make the written type ambiguous.
        if (matches.Count > 1)
        {
            node.AddError($"Generic type '{node.QualifiedName}' matches more than one definition; write all type arguments");
            return null;
        }

        return matches[0];
    }

    // The TypeParameterDefaultAttribute of a type parameter, or null when it has none.
    private static string? DefaultTypeAttribute(TypeDef definition, int index)
    {
        var parameter = definition.GenericParams[index].Name;

        return definition.GetCustomAttribs()
            .Where(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "TypeParameterDefaultAttribute" }
                        && a.Args is [string name, string]
                        && name == parameter)
            .Select(a => (string)a.Args[1])
            .FirstOrDefault();
    }

    // Resolves the default of a missing type parameter from the text in its attribute. A default that names an earlier
    // parameter takes that parameter's argument.
    private static TypeDesc? DefaultTypeArgument(TypeDef definition, int index, IReadOnlyList<TypeDesc> arguments,
        ModuleDef module, AstNode lookupNode, AstNode reportNode)
    {
        var text = DefaultTypeAttribute(definition, index);
        if (text is null)
        {
            return null;
        }

        return ResolveDefaultText(text, definition.GenericParams.Select(p => p.Name).ToList(), arguments, module,
            definition.Namespace);
    }

    // Resolves the default text of a type parameter. A default that names an earlier parameter takes that parameter's
    // argument. Only a plain name such as `string` is supported otherwise, since the metadata carries the name as text.
    private static TypeDesc? ResolveDefaultText(string text, IReadOnlyList<string> parameterNames,
        IReadOnlyList<TypeDesc> arguments, ModuleDef module, string @namespace)
    {
        for (var earlier = 0; earlier < arguments.Count && earlier < parameterNames.Count; earlier++)
        {
            if (parameterNames[earlier] == text)
            {
                return arguments[earlier];
            }
        }

        if (Primities.TryGetValue(text, out var primitive))
        {
            return primitive;
        }

        return module.FindType(@namespace, text) ?? module.FindType(RootNamespace, text);
    }

    // Whether a type parameter of a generic method has a default, which the TypeParameterDefaultAttribute on the method
    // says. A method from a compiled assembly is read the same way.
    public static bool MethodTypeParameterHasDefault(MethodDesc method, int index)
    {
        if (method is not MethodDef definition)
        {
            return false;
        }

        var parameterName = MethodTypeParameters(method)[index].Name;

        return definition.GetCustomAttribs().Any(a =>
            a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "TypeParameterDefaultAttribute" }
            && a.Args is [string name, string] && name == parameterName);
    }

    // The default of a trailing type parameter of a generic method, or null when it has none. The default is read from
    // the TypeParameterDefaultAttribute on the method, and an earlier parameter in it takes its resolved argument.
    public static TypeDesc? MethodTypeParameterDefault(MethodDesc method, int index, IReadOnlyList<TypeDesc> arguments,
        TypeDef containingType)
    {
        var parameters = MethodTypeParameters(method);
        var parameterName = parameters[index].Name;

        var text = method is MethodDef definition
            ? definition.GetCustomAttribs()
                .Where(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "TypeParameterDefaultAttribute" }
                            && a.Args is [string name, string] && name == parameterName)
                .Select(a => (string)a.Args[1])
                .FirstOrDefault()
            : null;

        if (text is null)
        {
            return null;
        }

        return ResolveDefaultText(text, [.. parameters.Select(p => p.Name)], arguments, containingType.Module,
            containingType.Namespace);
    }

    public static TypeDef? FindGenericDefinition(ModuleDef module, TypeName node, int arity) =>
        FindGenericTypeDefinitions(module, node, node, arity).FirstOrDefault();

    private static TypeDef? FindGenericTypeDefinition(ModuleDef module, AstNode lookupNode, string @namespace,
        string name)
    {
        if (@namespace.Length > 0)
        {
            return module.FindType(@namespace, name)
                   ?? module.Resolver.FindType($"{@namespace}.{name}") as TypeDef;
        }

        return module.FindType(RootNamespace, name)
               ?? FindInModuleNamespace(module, lookupNode, name)
               ?? FindInModuleByName(module, name)
               ?? FindInReferences(module, lookupNode, name);
    }

    // Generic definitions have the arity in their metadata name (`List`1`). When the source omits the type arguments,
    // the definition is found by trying the arities for the written name.
    public static IReadOnlyList<TypeDef> FindGenericTypeDefinitions(ModuleDef module, AstNode lookupNode,
        TypeName node, int? arity = null)
    {
        var (ns, writtenName) = SplitTypeName(node);
        if (writtenName.Length == 0)
        {
            return [];
        }

        var name = ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(writtenName));
        var definitions = new List<TypeDef>();
        var seen = new HashSet<TypeDef>(ReferenceEqualityComparer.Instance);

        for (var count = arity ?? 1; count <= (arity ?? 16); count++)
        {
            var definition = FindGenericTypeDefinition(module, lookupNode, ns, $"{name}`{count}");
            if (definition is not null && definition.GenericParams.Length > 0 && seen.Add(definition))
            {
                definitions.Add(definition);
            }
        }

        return definitions;
    }

    private static (string Namespace, string Name) SplitTypeName(TypeName node) => node switch
    {
        GenericTypeName generic => (generic.Namespace, generic.Name),
        QualifiedTypeName qualified when qualified.Type is SimpleTypeName simple => (qualified.Namespace, simple.Name),
        SimpleTypeName simple => (string.Empty, simple.Name),
        _ => (string.Empty, string.Empty)
    };

    public static bool TypeNameMatchesDefinition(TypeDef definition, TypeName node)
    {
        var (ns, writtenName) = SplitTypeName(node);
        var name = ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(writtenName));

        return StripTypeArity(definition.Name) == name
               && (ns.Length == 0 || definition.Namespace == ns);
    }

    public static string TypeDefinitionName(string name, int typeParameterCount) =>
        typeParameterCount == 0 ? name : $"{name}`{typeParameterCount}";

    public static string StripTypeArity(string name)
    {
        var tick = name.IndexOf('`');
        return tick < 0 ? name : name[..tick];
    }

    public static GenericParamType[] CreateGenericParameters(IReadOnlyList<string> names,
        IReadOnlyList<GenericConstraintClause>? clauses = null, bool isMethodParam = false,
        IReadOnlyList<TypeParameterVariance>? variances = null)
    {
        IReadOnlyList<GenericConstraintClause> declaredClauses = clauses ?? [];

        return [.. names.Select((name, index) =>
        {
            var attributes = GenericParameterAttributes.None;
            if (variances is not null && index < variances.Count)
            {
                attributes |= variances[index] switch
                {
                    TypeParameterVariance.Covariant => GenericParameterAttributes.Covariant,
                    TypeParameterVariance.Contravariant => GenericParameterAttributes.Contravariant,
                    _ => GenericParameterAttributes.None
                };
            }
            foreach (var clause in declaredClauses.Where(clause => clause.Parameter == name))
            {
                var kinds = clause.Constraints.Select(constraint => constraint.Kind).ToHashSet();
                if (kinds.Contains(GenericConstraintKind.Struct) || kinds.Contains(GenericConstraintKind.Unmanaged))
                {
                    // C# emits `struct` and `unmanaged` as non-nullable value types that can be constructed and adds
                    // the `System.ValueType` constraint to the constraint table. `unmanaged` additionally gets the
                    // `IsUnmanagedAttribute` custom attribute.
                    attributes |= GenericParameterAttributes.NotNullableValueTypeConstraint
                                  | GenericParameterAttributes.DefaultConstructorConstraint;
                }
                else
                {
                    if (kinds.Contains(GenericConstraintKind.Class))
                    {
                        attributes |= GenericParameterAttributes.ReferenceTypeConstraint;
                    }

                    if (kinds.Contains(GenericConstraintKind.New))
                    {
                        attributes |= GenericParameterAttributes.DefaultConstructorConstraint;
                    }
                }
            }

            return new GenericParamType(index, isMethodParam, name, attributes,
                ImmutableArray<GenericParamConstraint>.Empty);
        })];
    }

    // Variance is only meaningful on interface type parameters in Socordia. Other declarations reject it, so their
    // generic parameters never carry the CLR variance flags.
    public static void RejectVariance(AstNode declaration, IReadOnlyList<TypeParameterVariance> variances)
    {
        for (var index = 0; index < variances.Count; index++)
        {
            if (variances[index] == TypeParameterVariance.None)
            {
                continue;
            }

            var modifier = variances[index] == TypeParameterVariance.Covariant ? "out" : "in";
            declaration.AddError($"Variance modifier '{modifier}' is only allowed on interface type parameters");
        }
    }

    private enum VariancePosition
    {
        Input,
        Output,
        Invalid
    }

    // Checks that a use of a variant interface type parameter is in a matching position: `out` only in outputs, `in`
    // only in inputs. A variant parameter inside an invariant type argument or behind an array/byref is invalid in
    // either position, the same rule C# applies. Returns the first offending occurrence, or null when the use is valid.
    public static string? VarianceViolation(TypeDef type, TypeDesc usedType, bool output)
    {
        var parameters = type.GenericParams;
        if (parameters.Length == 0)
        {
            return null;
        }

        return Visit(usedType, output ? VariancePosition.Output : VariancePosition.Input);

        string? Visit(TypeDesc current, VariancePosition position)
        {
            switch (current)
            {
                case GenericParamType parameter when !parameter.IsMethodParam
                                                       && parameter.Index >= 0
                                                       && parameter.Index < parameters.Length:
                    var declared = parameters[parameter.Index];
                    if (declared.Attribs.HasFlag(GenericParameterAttributes.Covariant))
                    {
                        return position switch
                        {
                            VariancePosition.Output => null,
                            VariancePosition.Input =>
                                $"Invalid variance: type parameter '{declared.Name}' is covariant and is used in an input position",
                            _ => $"Invalid variance: type parameter '{declared.Name}' is used inside an invariant type"
                        };
                    }

                    if (declared.Attribs.HasFlag(GenericParameterAttributes.Contravariant))
                    {
                        return position switch
                        {
                            VariancePosition.Input => null,
                            VariancePosition.Output =>
                                $"Invalid variance: type parameter '{declared.Name}' is contravariant and is used in an output position",
                            _ => $"Invalid variance: type parameter '{declared.Name}' is used inside an invariant type"
                        };
                    }

                    return null;

                case TypeSpec spec:
                    var definitionParameters = spec.Definition.GenericParams;
                    for (var index = 0; index < spec.GenericParams.Count && index < definitionParameters.Length;
                         index++)
                    {
                        var nestedPosition = position;
                        var variance = definitionParameters[index].Attribs;
                        if (variance.HasFlag(GenericParameterAttributes.Covariant))
                        {
                            // A covariant generic type keeps the position of its argument.
                        }
                        else if (variance.HasFlag(GenericParameterAttributes.Contravariant))
                        {
                            nestedPosition = position switch
                            {
                                VariancePosition.Input => VariancePosition.Output,
                                VariancePosition.Output => VariancePosition.Input,
                                _ => VariancePosition.Invalid
                            };
                        }
                        else
                        {
                            nestedPosition = VariancePosition.Invalid;
                        }

                        var violation = Visit(spec.GenericParams[index], nestedPosition);
                        if (violation is not null)
                        {
                            return violation;
                        }
                    }

                    return null;

                case CompoundType compound:
                    return Visit(compound.ElemType, VariancePosition.Invalid);

                default:
                    return null;
            }
        }
    }

    // Reads the `where` clauses of a class or struct onto its generic parameters. Resolving the constraint types needs
    // the type definition and its type parameters, so it runs after every type of the compilation exists.
    public static void ApplyGenericConstraints(ClassDeclaration declaration, TypeDef type) =>
        ApplyGenericConstraints(declaration, type.GenericParams, declaration.GenericConstraints, type, type.Name, null);

    public static void ApplyMethodGenericConstraints(FunctionDefinition declaration, TypeDef containingType,
        IReadOnlyList<GenericParamType> parameters) =>
        ApplyGenericConstraints(declaration, parameters, declaration.Signature.GenericConstraints, containingType,
            declaration.Signature.Name.Name, parameters);

    private static void ApplyGenericConstraints(AstNode declaration, IReadOnlyList<GenericParamType> genericParameters,
        IReadOnlyList<GenericConstraintClause> genericConstraints, TypeDef type, string ownerName,
        IReadOnlyList<GenericParamType>? methodParams)
    {
        if (genericParameters.Count == 0)
        {
            return;
        }

        var module = type.Module;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var clause in genericConstraints)
        {
            if (!seen.Add(clause.Parameter))
            {
                declaration.AddError($"Type parameter '{clause.Parameter}' has more than one constraint clause");
                continue;
            }

            var parameter = genericParameters.FirstOrDefault(candidate => candidate.Name == clause.Parameter);
            if (parameter is null)
            {
                declaration.AddError($"Type parameter '{clause.Parameter}' is not declared by '{ownerName}'");
                continue;
            }

            var hasStruct = clause.Constraints.Any(constraint => constraint.Kind == GenericConstraintKind.Struct);
            var hasUnmanaged = clause.Constraints.Any(constraint => constraint.Kind == GenericConstraintKind.Unmanaged);
            var hasClass = clause.Constraints.Any(constraint => constraint.Kind == GenericConstraintKind.Class);
            var hasNotNull = clause.Constraints.Any(constraint => constraint.Kind == GenericConstraintKind.NotNull);
            var newIndex = clause.Constraints.FindIndex(constraint => constraint.Kind == GenericConstraintKind.New);
            var valueTypeLike = hasStruct || hasUnmanaged;

            if (valueTypeLike && hasClass)
            {
                declaration.AddError($"Type parameter '{clause.Parameter}' cannot have both 'class' and 'struct' constraints");
            }

            if (hasStruct && hasUnmanaged)
            {
                declaration.AddError($"Type parameter '{clause.Parameter}' cannot have both 'struct' and 'unmanaged' constraints");
            }

            if (valueTypeLike && newIndex >= 0)
            {
                declaration.AddError($"Type parameter '{clause.Parameter}' cannot combine 'struct' and 'new()' constraints");
            }

            if (newIndex >= 0 && newIndex != clause.Constraints.Count - 1)
            {
                declaration.AddError($"The 'new()' constraint of '{clause.Parameter}' must be the last constraint");
            }

            var constraints = ImmutableArray.CreateBuilder<GenericParamConstraint>();
            if (valueTypeLike)
            {
                var valueType = module.Resolver.Import(typeof(ValueType));
                constraints.Add(new GenericParamConstraint(new TypeSig(valueType), []));
            }

            if (hasUnmanaged)
            {
                AddGenericParameterAttribute(module, parameter, typeof(System.Runtime.CompilerServices.IsUnmanagedAttribute),
                    []);
            }

            if (hasNotNull)
            {
                AddGenericParameterAttribute(module, parameter, typeof(System.Runtime.CompilerServices.NullableAttribute),
                    [PrimType.Byte], (byte)1);
            }

            foreach (var item in clause.Constraints)
            {
                if (item.Kind != GenericConstraintKind.Type || item.Type is null)
                {
                    continue;
                }

                var resolved = TryGetTypeFromNode(item.Type, type, declaration, declaration, methodParams);
                if (resolved is null)
                {
                    declaration.AddError(
                        $"Constraint type '{item.Type}' for type parameter '{clause.Parameter}' was not found");
                    continue;
                }

                if (valueTypeLike && resolved is not TypeDefOrSpec { IsInterface: true })
                {
                    declaration.AddError(
                        $"The '{(hasUnmanaged ? "unmanaged" : "struct")}' constraint of '{clause.Parameter}' cannot be combined with '{item.Type}'");
                }
                else if (hasClass && resolved is TypeDefOrSpec { IsValueType: true })
                {
                    declaration.AddError(
                        $"The 'class' constraint of '{clause.Parameter}' cannot be combined with value type '{item.Type}'");
                }

                constraints.Add(new GenericParamConstraint(new TypeSig(resolved), []));
            }

            parameter.Constraints = constraints.ToImmutable();
        }
    }

    private static void AddGenericParameterAttribute(ModuleDef module, GenericParamType parameter,
        System.Type attributeType, TypeSig[] constructorParameters, params object[] arguments)
    {
        var imported = module.Resolver.Import(attributeType);
        var constructor = imported.FindMethod(".ctor", new MethodSig(PrimType.Void, constructorParameters));
        var attribute = new CustomAttrib(constructor, [.. arguments]);
        var attributes = parameter.CustomAttribs?.ToList() ?? [];
        attributes.Add(attribute);
        parameter.CustomAttribs = attributes;
    }

    private static readonly List<(TypeDef Definition, ImmutableArray<TypeDesc> Arguments, AstNode ReportNode)>
        PendingGenericConstraintChecks = [];

    private static readonly List<(Declaration Target, MixinReference Reference, MixinDeclaration Mixin)>
        PendingMixinConstraintChecks = [];

    public static void ClearGenericConstraintChecks()
    {
        PendingGenericConstraintChecks.Clear();
        PendingMixinConstraintChecks.Clear();
    }

    // Schedules the `where` clauses of a generic mixin against the type arguments of an `includes` clause. The check
    // runs right after the types and constructors exist, so `new()` sees the constructor a class actually has.
    public static void ScheduleMixinConstraintCheck(Declaration target, MixinReference reference,
        MixinDeclaration mixin)
    {
        if (mixin.TypeParameters.Count > 0 && mixin.GenericConstraints.Count > 0)
        {
            PendingMixinConstraintChecks.Add((target, reference, mixin));
        }
    }

    public static void ValidatePendingGenericConstraints()
    {
        var checks = PendingGenericConstraintChecks.ToList();
        PendingGenericConstraintChecks.Clear();

        foreach (var (definition, arguments, reportNode) in checks)
        {
            TypeArgumentsSatisfyConstraints(definition, arguments, reportNode);
        }
    }

    // Checks the type arguments of every applied generic mixin. Runs before `ImplementInterfacesStage` clears the type
    // mappings, which is why it has a stage of its own directly after `CollectTypesStage`.
    public static void ValidatePendingMixinConstraints()
    {
        var mixinChecks = PendingMixinConstraintChecks.ToList();
        PendingMixinConstraintChecks.Clear();

        foreach (var (target, reference, mixin) in mixinChecks)
        {
            ValidateMixinConstraints(target, reference, mixin);
        }
    }

    private static void ValidateMixinConstraints(Declaration target, MixinReference reference, MixinDeclaration mixin)
    {
        TypeDef? targetType = null;
        if (target is ClassDeclaration declaration)
        {
            Mappings.Types.TryGetValue(declaration, out targetType);
        }
        else if (target is EnumDeclaration @enum)
        {
            Mappings.Enums.TryGetValue(@enum, out targetType);
        }

        if (targetType is null)
        {
            return;
        }

        var arguments = new List<TypeDesc>(mixin.TypeParameters.Count);

        for (var index = 0; index < mixin.TypeParameters.Count; index++)
        {
            TypeName? argument = index < reference.TypeArguments.Count
                ? reference.TypeArguments[index]
                : index < mixin.TypeParameterDefaults.Count ? mixin.TypeParameterDefaults[index] : null;

            if (argument is null)
            {
                return;
            }

            // A default that names an earlier type parameter of the mixin takes that parameter's argument.
            if (index >= reference.TypeArguments.Count && argument is SimpleTypeName simple
                && mixin.TypeParameters.IndexOf(simple.Name) is var earlier && earlier >= 0 && earlier < index)
            {
                arguments.Add(arguments[earlier]);
                continue;
            }

            var resolved = TryGetTypeFromNode(argument, targetType, reference);
            if (resolved is null)
            {
                return;
            }

            arguments.Add(resolved);
        }

        // The clauses are checked as if the mixin's type parameters were method type parameters: they are in scope
        // while the constraint types are resolved, and their attributes carry class, struct, unmanaged and new().
        var parameters = CreateGenericParameters(mixin.TypeParameters, mixin.GenericConstraints, isMethodParam: true);
        ApplyGenericConstraints(target, parameters, mixin.GenericConstraints, targetType, mixin.Name, parameters);

        TypeArgumentsSatisfyConstraints(parameters, arguments, targetType.Module, mixin.Name, target,
            parameter => parameter.Index >= 0 && parameter.Index < arguments.Count ? arguments[parameter.Index] : null);
    }

    private static void ScheduleGenericConstraintCheck(TypeDef definition, ImmutableArray<TypeDesc> arguments,
        AstNode reportNode)
    {
        if (definition.GenericParams.Length == 0)
        {
            return;
        }

        PendingGenericConstraintChecks.Add((definition, arguments, reportNode));
    }

    // Checks the type arguments against the constraints of a generic definition when it is instantiated.
    private static bool TypeArgumentsSatisfyConstraints(TypeDef definition, IReadOnlyList<TypeDesc> arguments,
        AstNode reportNode) =>
        TypeArgumentsSatisfyConstraints(definition.GenericParams, arguments, definition.Module, definition.Name,
            reportNode,
            parameter => !parameter.IsMethodParam && parameter.Index >= 0 && parameter.Index < arguments.Count
                ? arguments[parameter.Index]
                : null);

    public static IReadOnlyList<GenericParamType> MethodTypeParameters(MethodDesc method) =>
        [.. method.GenericParams.OfType<GenericParamType>().Where(parameter => parameter.IsMethodParam)];

    // Checks the explicit or inferred type arguments of a generic method call against its `where` clauses.
    public static bool MethodTypeArgumentsSatisfyConstraints(MethodDesc method, IReadOnlyList<TypeDesc> arguments,
        ModuleDef module, AstNode? reportNode) =>
        TypeArgumentsSatisfyConstraints(MethodTypeParameters(method), arguments, module, method.Name, reportNode,
            parameter => parameter.IsMethodParam && parameter.Index >= 0 && parameter.Index < arguments.Count
                ? arguments[parameter.Index]
                : null);

    private static bool TypeArgumentsSatisfyConstraints(IReadOnlyList<GenericParamType> parameters,
        IReadOnlyList<TypeDesc> arguments, ModuleDef module, string ownerName, AstNode? reportNode,
        Func<GenericParamType, TypeDesc?> bind)
    {
        for (var index = 0; index < parameters.Count && index < arguments.Count; index++)
        {
            var parameter = parameters[index];
            var argument = arguments[index];

            if (parameter.Attribs.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint)
                && !IsReferenceTypeArgument(argument))
            {
                reportNode?.AddError($"Type argument '{argument.Name}' for type parameter '{parameter.Name}' of " +
                                    $"'{ownerName}' violates the 'class' constraint");
                return false;
            }

            var isUnmanaged = HasGenericParameterAttribute(parameter, "System.Runtime.CompilerServices",
                "IsUnmanagedAttribute");

            if (parameter.Attribs.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint)
                && !IsValueTypeArgument(argument))
            {
                var constraintName = isUnmanaged ? "unmanaged" : "struct";
                reportNode?.AddError($"Type argument '{argument.Name}' for type parameter '{parameter.Name}' of " +
                                    $"'{ownerName}' violates the '{constraintName}' constraint");
                return false;
            }

            if (isUnmanaged && !IsUnmanagedTypeArgument(argument))
            {
                reportNode?.AddError($"Type argument '{argument.Name}' for type parameter '{parameter.Name}' of " +
                                    $"'{ownerName}' violates the 'unmanaged' constraint");
                return false;
            }

            if (parameter.Attribs.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint)
                && !HasPublicParameterlessConstructor(argument))
            {
                reportNode?.AddError($"Type argument '{argument.Name}' for type parameter '{parameter.Name}' of " +
                                    $"'{ownerName}' violates the 'new()' constraint");
                return false;
            }

            foreach (var constraint in parameter.Constraints)
            {
                var constraintType = constraint.Sig.Type;

                // `struct` carries `System.ValueType` as its constraint in the metadata; the flag above already
                // checked the value type requirement.
                if (parameter.Attribs.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint)
                    && IsSystemValueType(constraintType))
                {
                    continue;
                }

                if (!ArgumentSatisfiesConstraint(argument, constraintType, module, bind))
                {
                    reportNode?.AddError($"Type argument '{argument.Name}' for type parameter '{parameter.Name}' of " +
                                        $"'{ownerName}' violates the constraint '{constraintType.Name}'");
                    return false;
                }
            }
        }

        return true;
    }

    private static bool ArgumentSatisfiesConstraint(TypeDesc argument, TypeDesc constraintType, ModuleDef module,
        Func<GenericParamType, TypeDesc?> bind)
    {
        constraintType = SubstituteConstraintTypeParameters(constraintType, bind);

        return SatisfiesTypeConstraint(argument, constraintType, module);
    }

    // `where T : IComparable<T>` stores the constraint with the generic parameter of the definition. At the
    // instantiation the actual type arguments take its place, so `IComparable<T>` becomes `IComparable<i32>`.
    private static TypeDesc SubstituteConstraintTypeParameters(TypeDesc type, Func<GenericParamType, TypeDesc?> bind)
    {
        switch (type)
        {
            case GenericParamType parameter when bind(parameter) is { } replacement:
                return replacement;

            case TypeSpec spec:
            {
                var changed = false;
                var replaced = ImmutableArray.CreateBuilder<TypeDesc>(spec.GenericParams.Count);

                foreach (var argument in spec.GenericParams)
                {
                    var substituted = SubstituteConstraintTypeParameters(argument, bind);
                    changed |= !ReferenceEquals(substituted, argument);
                    replaced.Add(substituted);
                }

                return changed ? spec.Definition.GetSpec(replaced.ToImmutable()) : spec;
            }

            default:
                return type;
        }
    }

    private static bool SatisfiesTypeConstraint(TypeDesc argument, TypeDesc constraintType, ModuleDef module)
    {
        if (argument == constraintType)
        {
            return true;
        }

        if (argument is GenericParamType parameter)
        {
            return GenericParameterSatisfiesConstraint(parameter, constraintType);
        }

        if (constraintType == PrimType.Object && IsReferenceTypeArgument(argument))
        {
            return true;
        }

        if (argument is TypeDefOrSpec declared
            && (declared.Inherits(constraintType) || ImplicitTypeCastTable.Implements(declared, constraintType)))
        {
            return true;
        }

        // A primitive is not a TypeDef, so its runtime type carries the interfaces it implements (`i32` implements
        // `System.IComparable<i32>`).
        if (ImportRuntimeType(argument, module) is TypeDefOrSpec runtime
            && (runtime.Inherits(constraintType) || ImplicitTypeCastTable.Implements(runtime, constraintType)))
        {
            return true;
        }

        return ImplicitTypeCastTable.CanAssignTo(argument, constraintType);
    }

    private static bool GenericParameterSatisfiesConstraint(GenericParamType parameter, TypeDesc constraintType,
        HashSet<GenericParamType>? visited = null)
    {
        visited ??= [];
        if (parameter == constraintType)
        {
            return true;
        }

        if (!visited.Add(parameter))
        {
            return false;
        }

        try
        {
            if (constraintType is GenericParamType target)
            {
                return parameter.Constraints.Any(constraint =>
                    constraint.Sig.Type is GenericParamType other
                    && GenericParameterSatisfiesConstraint(other, target, visited));
            }

            if (constraintType == PrimType.Object && GenericParameterImpliesReference(parameter, []))
            {
                return true;
            }

            if (IsSystemValueType(constraintType)
                && parameter.Attribs.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint))
            {
                return true;
            }

            foreach (var constraint in parameter.Constraints)
            {
                var type = constraint.Sig.Type;
                if (type == constraintType)
                {
                    return true;
                }

                if (type is GenericParamType other)
                {
                    if (GenericParameterSatisfiesConstraint(other, constraintType, visited))
                    {
                        return true;
                    }
                }
                else if (type is TypeDefOrSpec declared
                         && (declared.Inherits(constraintType) || ImplicitTypeCastTable.Implements(declared, constraintType)))
                {
                    return true;
                }
                else if (ImplicitTypeCastTable.CanAssignTo(type, constraintType))
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            visited.Remove(parameter);
        }
    }

    private static bool GenericParameterImpliesReference(GenericParamType parameter, HashSet<GenericParamType> visited)
    {
        if (!visited.Add(parameter))
        {
            return false;
        }

        if (parameter.Attribs.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint))
        {
            return true;
        }

        if (parameter.Attribs.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint))
        {
            return false;
        }

        return parameter.Constraints.Any(constraint =>
        {
            var type = constraint.Sig.Type;
            return type is TypeDefOrSpec declared
                       ? !declared.IsValueType && !declared.IsInterface
                       : type is GenericParamType other && GenericParameterImpliesReference(other, visited);
        });
    }

    private static bool IsReferenceTypeArgument(TypeDesc type) => type switch
    {
        GenericParamType parameter => GenericParameterImpliesReference(parameter, []),
        PrimType primitive => !primitive.IsValueType,
        TypeDefOrSpec declared => !declared.IsValueType,
        ArrayType or MDArrayType => true,
        _ => false
    };

    private static bool IsValueTypeArgument(TypeDesc type) => type switch
    {
        PrimType primitive => primitive.IsValueType,
        TypeDefOrSpec declared => declared.IsValueType,
        GenericParamType parameter => parameter.Attribs.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint),
        _ => false
    };

    private static bool HasPublicParameterlessConstructor(TypeDesc type)
    {
        if (IsValueTypeArgument(type))
        {
            return true;
        }

        if (type is GenericParamType parameter)
        {
            return parameter.Attribs.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint);
        }

        if (type is not TypeDefOrSpec declared || declared.IsInterface)
        {
            return false;
        }

        return declared.Methods.Any(method => method.IsConstructor && !method.IsStatic
                                             && method.ParamSig.Count == 1
                                             && (method.Attribs & MethodAttributes.MemberAccessMask)
                                             == MethodAttributes.Public);
    }

    private static bool IsSystemValueType(TypeDesc type) =>
        type is TypeDefOrSpec { Namespace: "System", Name: "ValueType" };

    private static bool HasGenericParameterAttribute(GenericParamType parameter, string @namespace, string name) =>
        parameter.CustomAttribs.Any(attribute =>
            attribute.Type is { } attributeType
            && attributeType.Namespace == @namespace
            && attributeType.Name == name);

    private static bool IsUnmanagedTypeArgument(TypeDesc type) =>
        IsUnmanagedTypeArgument(type, new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance));

    private static bool IsUnmanagedTypeArgument(TypeDesc type, HashSet<TypeDesc> visited)
    {
        switch (type)
        {
            case PrimType primitive:
                return primitive.IsValueType;
            case GenericParamType parameter:
                if (HasGenericParameterAttribute(parameter, "System.Runtime.CompilerServices", "IsUnmanagedAttribute"))
                {
                    return true;
                }

                return parameter.Constraints.Any(constraint =>
                    constraint.Sig.Type is GenericParamType other && IsUnmanagedTypeArgument(other, visited));
            case PointerType:
                return true;
            case TypeDefOrSpec declared:
                if (!declared.IsValueType)
                {
                    return false;
                }

                if (!visited.Add(declared))
                {
                    return true;
                }

                return declared.Fields.Where(field => !field.IsStatic)
                    .All(field => IsUnmanagedTypeArgument(field.Type, visited));
            default:
                return false;
        }
    }

    // The instance methods a type offers: its own first, then the ones of its base class or of the interfaces it
    // inherits. A call through a derived class or interface therefore finds the inherited members.
    public static IEnumerable<MethodDesc> InstanceMethods(TypeDesc type)
    {
        var result = new List<MethodDesc>();
        CollectInstanceMethods(type, result, new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance));
        return result;
    }

    private static void CollectInstanceMethods(TypeDesc type, List<MethodDesc> result, HashSet<TypeDesc> visited)
    {
        if (type is not TypeDefOrSpec declared || !visited.Add(declared))
        {
            return;
        }

        result.AddRange(declared.Methods);

        if (declared.IsInterface)
        {
            foreach (var inherited in declared.Interfaces.OfType<TypeDefOrSpec>())
            {
                CollectInstanceMethods(inherited, result, visited);
            }
        }
        else if (declared.BaseType is { } baseType)
        {
            CollectInstanceMethods(baseType, result, visited);
        }
    }

    // A field declared on the type or inherited from a base class.
    public static FieldDesc? FindFieldInHierarchy(TypeDesc type, string name)
    {
        var visited = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);

        for (TypeDesc? current = type; current is TypeDefOrSpec declared && visited.Add(declared);
             current = declared.BaseType)
        {
            if (declared.FindField(name, false) is { } field)
            {
                return field;
            }
        }

        return null;
    }

    // The fields of a type and its bases, with the substitutions of a generic type applied to the inherited ones.
    public static IReadOnlyList<FieldDesc> InstanceFieldsOf(TypeDesc type)
    {
        var result = new List<FieldDesc>();
        var visited = new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance);

        for (TypeDesc? current = type; current is TypeDefOrSpec declared && visited.Add(declared);
             current = declared.BaseType)
        {
            result.AddRange(declared.Fields);
        }

        return result;
    }

    // The type of `this` inside a generic type definition: the definition with its own parameters substituted.
    public static TypeDesc SelfType(this TypeDef type)
    {
        if (type.GenericParams.Length == 0)
        {
            return type;
        }

        var arguments = ImmutableArray.CreateBuilder<TypeDesc>(type.GenericParams.Length);
        foreach (var parameter in type.GenericParams)
        {
            arguments.Add(parameter);
        }

        return type.GetSpec(arguments.ToImmutable());
    }

    // Set once by the driver. Units are created in this namespace, so declared unit names are looked up here.
    public static string RootNamespace { get; set; } = string.Empty;

    // Namespaces of referenced libraries. A unit from a library lives in its namespace, not the current one.
    public static List<string> ReferenceNamespaces { get; } = [];

    // The assemblies the references point at. A wildcard import needs them: which namespaces lie below `System.Text`
    // is only known from the assemblies themselves.
    public static List<string> ReferenceAssemblies { get; } = [];

    private static List<string>? _namespacesOfReferences;
    private static List<(string Group, string Namespace, string Name)>? _unitGroupsOfReferences;
    private static readonly Dictionary<string, string[]> _wildcardNamespaces = new(StringComparer.Ordinal);
    private static readonly object ReferenceLock = new();

    // The driver sets the references for each compilation, so a list cached from an earlier one has to be dropped.
    public static void ForgetReferenceNamespaces()
    {
        lock (ReferenceLock)
        {
            _namespacesOfReferences = null;
            _wildcardNamespaces.Clear();
        }
    }

    // A unit group is read from the types of the references, so its list belongs to the compilation as well.
    public static void ForgetUnitGroups()
    {
        lock (ReferenceLock)
        {
            _unitGroupsOfReferences = null;
        }
    }

    // The unit groups the referenced assemblies declare, read once per compilation: the group name and the type its base
    // unit stands for. The registration is the annotation that `CollectUnitsListener` writes onto that unit.
    private static List<(string Group, string Namespace, string Name)> UnitGroupsOfReferences()
    {
        lock (ReferenceLock)
        {
            if (_unitGroupsOfReferences is not null)
                return _unitGroupsOfReferences;

            List<(string, string, string)> groups = [];

            foreach (var assembly in ReferenceAssemblies)
            {
                try
                {
                    foreach (var type in Assembly.LoadFrom(assembly).GetExportedTypes())
                    {
                        if (type.Namespace is not { Length: > 0 } ns)
                            continue;

                        foreach (var attrib in type.GetCustomAttributesData())
                        {
                            if (attrib.AttributeType is { Namespace: "Socordia.Core.CompilerService", Name: "UnitGroupAttribute" }
                                && attrib.ConstructorArguments is [{ Value: string group }])
                            {
                                groups.Add((group, ns, type.Name));
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    // A library that does not load contributes no groups, but must not stop the compilation.
                }
            }

            return _unitGroupsOfReferences = groups;
        }
    }

    // Every namespace the referenced assemblies declare, read once per compilation.
    private static List<string> NamespacesOfReferences()
    {
        lock (ReferenceLock)
        {
            if (_namespacesOfReferences is not null)
                return _namespacesOfReferences;

            HashSet<string> namespaces = new(StringComparer.Ordinal);

            foreach (var assembly in ReferenceAssemblies)
            {
                try
                {
                    foreach (var type in Assembly.LoadFrom(assembly).GetExportedTypes())
                    {
                        if (type.Namespace is { Length: > 0 } declared)
                            namespaces.Add(declared);
                    }
                }
                catch (Exception)
                {
                    // A library that does not load contributes no namespaces, but must not stop the compilation.
                }
            }

            return _namespacesOfReferences = [.. namespaces];
        }
    }

    // The namespaces below the given one, as the referenced assemblies declare them. `System.Text.*` names
    // `System.Text` itself as well, so its own types need no second import.
    private static string[] WildcardNamespaces(string path)
    {
        lock (ReferenceLock)
        {
            if (_wildcardNamespaces.TryGetValue(path, out var known))
                return known;

            return _wildcardNamespaces[path] = [.. NamespacesOfReferences()
                .Where(ns => ns.StartsWith(path + ".", StringComparison.Ordinal))];
        }
    }

    // The namespaces a node's document reaches through its imports. A wildcard import stands for the namespaces below
    // its path, so the document does not have to list every one of them.
    public static IEnumerable<string> ImportedNamespaces(AstNode node)
    {
        var root = RootBlockOf(node);
       if (root is null)
            return [];

        List<string> namespaces = [];

        foreach (var import in root.Children.OfType<ImportStatement>())
        {
            var path = PathOf(import.Expression);
            if (path.Length == 0)
                continue;

            namespaces.Add(path);

            if (import.Wildcard)
                namespaces.AddRange(WildcardNamespaces(path));
        }

        return namespaces;
    }

    // Whether an extension method of this holder namespace is in scope at the node. As in C#, an extension is in scope
    // when its namespace is imported, or when it is the namespace the document itself declares.
    public static bool IsExtensionInScope(AstNode node, string holderNamespace) =>
        holderNamespace == (ModuleNamespaceOf(node) ?? RootNamespace)
        || ImportedNamespaces(node).Contains(holderNamespace, StringComparer.Ordinal)
        || ReferenceNamespaces.Contains(holderNamespace, StringComparer.Ordinal);

    // The namespaces a node can reach a name in: the imports of its document and the references of the compilation.
    public static IEnumerable<string> VisibleNamespaces(AstNode node) =>
        ImportedNamespaces(node).Concat(ReferenceNamespaces).Distinct(StringComparer.Ordinal);

    // The dotted path of the name, as `System.Text` is written in an import.
    private static string PathOf(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        BinaryOperatorExpression { Operator: "." } access => JoinPath(PathOf(access.Left), PathOf(access.Right)),
        _ => string.Empty
    };

    private static string JoinPath(string left, string right) =>
        left.Length == 0 ? right : right.Length == 0 ? left : left + "." + right;

    private static RootBlock? RootBlockOf(AstNode node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is RootBlock root)
                return root;
        }

        return null;
    }

    public static IEnumerable<string> ReferenceNamespacesFor(ModuleDef module) => ReferenceNamespaces;

    // The namespace the document of a node declares, or the root namespace when it declares none. A type a pass
    // creates for a name of the document belongs there, so every use of the name in the document finds it.
    public static string DocumentNamespaceOf(Driver driver, AstNode node) =>
        ModuleNamespaceOf(node) ?? driver.Settings.RootNamespace;

    // A type of another namespace of the same compilation, such as an interface of the base library.
    private static TypeDef? FindInModuleByName(ModuleDef module, string name) =>
        module.TypeDefs.FirstOrDefault(type => type.Name == name);

    // A document that declares a module creates its types in the namespace of the module, not in the root namespace.
    private static TypeDef? FindInModuleNamespace(ModuleDef module, AstNode node, string name)
    {
        var ns = ModuleNamespaceOf(node);

        return ns is null ? null : module.FindType(ns, name);
    }

    // The namespace the document of a node declares, or null when it declares none.
    private static string? ModuleNamespaceOf(AstNode node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is RootBlock root)
                return root.Children.OfType<ModuleDeclaration>().FirstOrDefault()?.Canonicalize();
        }

        return null;
    }

    public static TypeDef? FindInReferencesPublic(ModuleDef module, AstNode node, string name) =>
        FindInReferences(module, node, name);

    // A name that carries a prefix: `kW` is the unit `KiloWatt` the prefix pass built. The caller looks the written
    // name up plainly first, so a declared unit always wins over the one the prefix builds.
    private static TypeDef? FindPrefixedUnit(AstNode node, string unitName, Func<string, TypeDef?> findType)
    {
        if (!UnitPrefixes.TryDecompose(unitName, out var prefix, out var rest))
        {
            return null;
        }

        return findType(UnitPrefixes.PrefixedTypeName(prefix, rest)) is { } type && type.IsUnitType() ? type : null;
    }

    // The type a unit group name stands for: the unit its declaration list starts with. The group is recorded on that
    // unit, so the name works in every module that imports the declaring one.
    private static TypeDef? FindUnitGroup(ModuleDef module, AstNode node, string groupName)
    {
        // A group of this compilation, declared in another document.
        foreach (var type in module.TypeDefs)
        {
            if (type.IsUnitType() && type.StandsForUnitGroup(groupName))
            {
                return type;
            }
        }

        // A group of a referenced library, in a namespace the node can reach.
        foreach (var (group, ns, name) in UnitGroupsOfReferences())
        {
            if (group == groupName && VisibleNamespaces(node).Contains(ns)
                && module.Resolver.FindType($"{ns}.{name}") is TypeDef type)
            {
                return type;
            }
        }

        return null;
    }

    // The type a unit type name stands for: the canonical name a written composite already built (`Cm2`), a unit the
    // prefix pass built from the written name (`KiloWatt` for `kW`), or the base unit a group name stands for.
    private static TypeDef? FindUnitType(ModuleDef module, AstNode node, string name, string writtenName) =>
        FindSimpleType(module, node, name)
        ?? FindPrefixedUnit(node, writtenName, candidate => FindSimpleType(module, node, candidate))
        ?? FindUnitGroup(module, node, writtenName);

    // A type of the module or of a reference, looked up the way a type name is looked up at this point: in the root
    // namespace, in the namespace of the document, anywhere in the module, then in the imported references.
    private static TypeDef? FindSimpleType(ModuleDef module, AstNode node, string name)
    {
        name = ParsingUtils.ToPascalCase(ParsingUtils.NormalizeUnitName(name));

        return module.FindType(RootNamespace, name)
               ?? FindInModuleNamespace(module, node, name)
               ?? FindInModuleByName(module, name)
               ?? FindInReferences(module, node, name);
    }

    private static TypeDef? FindInReferences(ModuleDef module, AstNode node, string name)
    {
        foreach (var ns in VisibleNamespaces(node))
        {
            // FindType only searches the module being built; a referenced type is found through the resolver.
            var type = module.Resolver.FindType($"{ns}.{name}");
            if (type is TypeDef def)
            {
                return def;
            }
        }

        return null;
    }

    public static TypeDesc? GetTypeFromNode(TypeName node, ModuleDef module, AstNode? context = null)
    {
        if (node is NoTypeName)
        {
            return null;
        }

        var lookup = context ?? node;

        if (node is DisjunctionTypeName disjunction)
        {
            return DisjunctionTypes.GetOrCreate(disjunction, module);
        }

        if (node is GenericTypeName generic)
        {
            var resolved = ResolveGenericType(generic, module, lookup, lookup,
                argument => GetTypeFromNode(argument, module, context));
            if (resolved is null && !generic.Errors.Any())
            {
                generic.AddError($"Type '{generic.QualifiedName}<{string.Join(", ", generic.GenericArguments)}>' not found");
            }

            return resolved;
        }

        if (node is ArrayTypeName array)
        {
            var elementType = GetTypeFromNode(array.ElementType, module, context);
            if (elementType is null)
            {
                return null;
            }

            return array.Dimensions == 1
                ? elementType.CreateArray()
                : new MDArrayType(elementType, array.Dimensions,
                    ImmutableArray<int>.Empty, ImmutableArray<int>.Empty, ImmutableArray<TypeModifier>.Empty);
        }

        if (node is PointerTypeName pointer)
        {
            var pointedType = GetTypeFromNode(pointer.Type, module, context);
            if (pointedType is null)
            {
                return null;
            }

            return pointer.Kind switch
            {
                PointerKind.Transient => pointedType.CreatePointer(),
                PointerKind.Reference => pointedType.CreateByref(),
                _ => throw new InvalidOperationException("Invalid pointerkind")
            };
        }

        if (node is SimpleTypeName id)
        {
            if (Primities.TryGetValue(id.Name, out var prim))
            {
                return prim;
            }

            // `decimal` is a primitive name whose type is a struct of the runtime.
            if (RuntimePrimities.TryGetValue(id.Name, out var runtimeName))
            {
                return module.Resolver.FindType(runtimeName);
            }
        }

        if (node is SimpleTypeName declared)
        {
            // Units are created with ToPascalCase, so the name is looked up the same way.
            if (FindSimpleType(module, lookup, declared.Name) is { } declaredType)
            {
                return declaredType;
            }

            // A unit group name is a type of its own: `let m: mass` is the base unit of the group.
            if (FindUnitGroup(module, lookup, declared.Name) is { } group)
            {
                return group;
            }
        }

        if (node is UnitTypeName unitTypeName)
        {
            // `unit cm*cm` is the composite type the collector declared as `Cm2`; `unit kW` is the prefixed type the
            // prefix pass built as `KiloWatt`.
            if (FindUnitType(module, unitTypeName, unitTypeName.Unit.Name, unitTypeName.WrittenUnit) is { } unitType)
                return unitType;

            // Without an error here a typo such as `unit kmm` would surface only as an IR verification failure.
            if (!unitTypeName.Errors.Any())
                unitTypeName.AddError($"Unit '{unitTypeName.WrittenUnit}' is not defined");
            throw new Exception($"Unit '{unitTypeName.WrittenUnit}' is not defined");
        }

        if (node is QualifiedTypeName qname)
        {
            if (qname.Type is SimpleTypeName simple)
            {
                var type = module.FindType(qname.Namespace, simple.Name);
                if (type != null)
                {
                    return type;
                }

                return module.Resolver.FindType(qname.ToString()) as TypeDef;
            }
        }

        throw new Exception($"cannot get type {node} from node");
    }

    public static void CreateInstanceFields(TypeDef type, Declaration declaration)
    {
        foreach (var field in declaration.Children.OfType<VariableStatement>())
        {
            var attributes = System.Reflection.FieldAttributes.Public;

            if (field.HasModifier(Modifier.Static))
            {
                attributes |= System.Reflection.FieldAttributes.Static;
            }

            var fieldType = GetFieldType(field, type);
            type.CreateField(field.Name, fieldType, attributes);
        }
    }

    // A field needs a type, because there is no initializer to deduce one from at this point.
    private static TypeDesc GetFieldType(VariableStatement field, TypeDef type)
    {
        if (field.Type is NoTypeName)
        {
            field.AddError($"Field '{field.Name}' needs a type");
            return PrimType.Void;
        }

        return GetTypeFromNode(field.Type, type);
    }

    public static TypeAttributes GetTypeModifiers(Declaration node)
    {
        var attrs = TypeAttributes.Public | TypeAttributes.BeforeFieldInit;

        foreach (var modifier in node.Modifiers)
        {
            attrs |= modifier switch
            {
                Modifier.Static => TypeAttributes.Sealed | TypeAttributes.Abstract,
                Modifier.Abstract => TypeAttributes.Abstract,
                Modifier.Sealed => TypeAttributes.Sealed,
                Modifier.Internal => TypeAttributes.NotPublic,
                Modifier.Public => TypeAttributes.Public,
                // Validated on functions; on a type it is reported by the language feature stage.
                Modifier.Async => 0,
                _ => throw new NotImplementedException()
            };
        }

        if (node.Modifiers.Contains(Modifier.Private) || node.Modifiers.Contains(Modifier.Internal))
        {
            attrs &= ~TypeAttributes.Public;
        }

        return attrs;
    }

    public static object? GetLiteralValue(AstNode? node)
    {
        if (node is LiteralNode lit)
        {
            return lit.Value;
        }

        return null;
    }

    public static bool IsUnitType(this TypeDef type)
    {
        var attribs = type.GetCustomAttribs();

        return attribs.Any(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "MeasureAttribute" });
    }

    // Whether a prefix may be put on this unit: its group is `prefixed`, which the listener emits as an annotation, so
    // the answer also holds for a unit of a referenced library.
    public static bool AcceptsUnitPrefixes(this TypeDef type) =>
        type.GetCustomAttribs().Any(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "PrefixedAttribute" });

    // Whether the type is the base unit of a unit group with this name. The name travels as an annotation, so the group
    // name is a type name in any module that imports the one that declared it.
    public static bool StandsForUnitGroup(this TypeDef type, string groupName) =>
        type.GetCustomAttribs().Any(a => a.Type is { Namespace: "Socordia.Core.CompilerService", Name: "UnitGroupAttribute" }
                                           && a.Args is [string name] && name == groupName);

    public static FieldAttributes GetFieldModifiers(ParameterDeclaration parameter)
    {
        return FieldAttributes.Public | FieldAttributes.InitOnly;
    }

    public static void EmitAnnotation(Annotation annotation, ModuleEntity entity, AstNode reportTo)
    {
        AppendAttributeToName();

        // The declaration is the lookup context, so an import in its document makes the attribute's namespace visible.
        var type = GetTypeFromNode(annotation.Name, entity.Module, reportTo);
        if (type == null)
        {
            // The annotation is held in the declaration's properties, not among its children, so an error on the
            // annotation itself would never reach the message list: it goes on the declaration.
            reportTo.AddError($"Attribute type '{annotation.Name}' not found");
            return;
        }

        // A positional argument is a constant passed to the constructor. A named argument `Name = constant` sets the
        // property of that name after the constructor has run, as C# does for attribute properties.
        List<object?> arguments = [];
        List<CustomAttribProp> properties = [];
        foreach (var child in annotation.Children)
        {
            if (child is LiteralNode literal)
            {
                arguments.Add(literal.Value);
                continue;
            }

            // An enum constant `Enum::Member` is passed as its raw value, which is how the blob stores an enum argument.
            if (child is BinaryOperatorExpression { Operator: "::" } enumReference)
            {
                if (!TryGetEnumConstant(enumReference, entity.Module, reportTo, out var enumValue))
                {
                    return;
                }

                arguments.Add(enumValue);
                continue;
            }

            if (child is BinaryOperatorExpression { Operator: "=", Left: Identifier { Name: var propertyName }, Right: LiteralNode value })
            {
                // The property's type comes from the attribute type, since the metadata describes that property.
                var setter = type.Methods.FirstOrDefault(method => method.Name == $"set_{propertyName}");
                var propertyType = setter is null || setter.ParamSig.Count == 0 ? null : setter.ParamSig[^1].Type;
                if (propertyType is null)
                {
                    reportTo.AddError($"Attribute '{annotation.Name}' has no property '{propertyName}'");
                    return;
                }

                properties.Add(new CustomAttribProp
                {
                    Name = propertyName,
                    Type = propertyType,
                    Value = value.Value,
                    IsField = false
                });
                continue;
            }

            reportTo.AddError("Annotation arguments must be constants.");
            return;
        }

        // Every constructor is an instance method, so its first signature parameter is the receiver.
        const int ConstructorReceiver = 1;

        var constructor = type.Methods
            .Where(method => method.IsConstructor && !method.IsStatic)
            .FirstOrDefault(method => AcceptsArgumentCount(method, arguments.Count, ConstructorReceiver));

        if (constructor is null)
        {
            reportTo.AddError($"No constructor of '{type.Name}' matches the annotation arguments");
            return;
        }

        // A parameter the annotation leaves out takes its default, so `@TestMethod` works although the constructor of
        // MSTest's attribute declares its caller info as optional parameters.
        for (var index = arguments.Count; index + ConstructorReceiver < constructor.ParamSig.Count; index++)
        {
            if (!TryGetDefaultValue(constructor, index + ConstructorReceiver, out var fallback))
            {
                reportTo.AddError($"No constructor of '{type.Name}' matches the annotation arguments");
                return;
            }

            arguments.Add(fallback);
        }

        // Cilica cannot write named arguments into the metadata yet (CustomAttrib.EncodeNamedArgs is not implemented), so an
        // attribute with a named argument is not emitted. Its meaning still applies at compile time; see SuppressMessage.
        if (properties.Count > 0)
        {
            return;
        }

        var attrib = new CustomAttrib(constructor, [.. arguments]);
        entity.GetCustomAttribs(false).Add(attrib);
        return;

        void AppendAttributeToName()
        {
            if (LastNameSegment(annotation) is SimpleTypeName simple && !simple.Name.EndsWith("Attribute"))
            {
                simple.Name += "Attribute";
            }
        }
    }

    // The type a name in an annotation argument stands for, or null when no type has that name. Unlike GetTypeFromNode
    // it does not throw, so the caller reports the argument as not constant.
    private static TypeDesc? FindAnnotationType(TypeName name, ModuleDef module, AstNode lookup)
    {
        if (name is SimpleTypeName simple && FindSimpleType(module, lookup, simple.Name) is { } simpleType)
        {
            return simpleType;
        }

        return name is QualifiedTypeName qualified && qualified.Type is SimpleTypeName qualifiedSimple
            ? module.FindType(qualified.Namespace, qualifiedSimple.Name) ?? module.Resolver.FindType(qualified.ToString()) as TypeDef
            : null;
    }

    // Reads `Enum::Member` in an annotation argument as the raw value of the member, boxed in the enum's underlying type.
    private static bool TryGetEnumConstant(BinaryOperatorExpression reference, ModuleDef module, AstNode reportTo,
        out object? value)
    {
        value = null;

        // The name is looked up from the declaration, whose imports apply to the annotation.
        var enumType = TypeNameOf(reference.Left) is { } enumName
            ? FindAnnotationType(enumName, module, reportTo)
            : null;

        if (enumType is not TypeDef { IsEnum: true } enumDef
            || reference.Right is not Identifier member
            || enumDef.Fields.SingleOrDefault(field => field.Name == member.Name) is not { HasDefaultValue: true } literal)
        {
            reportTo.AddError("Annotation arguments must be constants.");
            return false;
        }

        // The enum stores its raw value in `value__`; the literal already holds that value, so only the boxing type matters.
        var underlying = enumDef.Fields.Single(field => field.Name == "value__").Type;
        value = Convert.ChangeType(literal.DefaultValue,
            underlying.Kind switch
            {
                TypeKind.SByte => TypeCode.SByte,
                TypeKind.Byte => TypeCode.Byte,
                TypeKind.Int16 => TypeCode.Int16,
                TypeKind.UInt16 => TypeCode.UInt16,
                TypeKind.UInt32 => TypeCode.UInt32,
                TypeKind.Int64 => TypeCode.Int64,
                TypeKind.UInt64 => TypeCode.UInt64,
                _ => TypeCode.Int32
            },
            System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }

    // Writes each default type of a generic declaration as a TypeParameterDefaultAttribute, so a consumer in another
    // assembly can fill the missing type arguments. A parameter without a default has no attribute.
    public static void EmitTypeParameterDefaults(ClassDeclaration declaration, ModuleEntity entity,
        ModuleDef module) =>
        EmitTypeParameterDefaults(declaration.TypeParameters, declaration.TypeParameterDefaults, entity, module);

    // The same for a generic function or method, whose type parameters come from its signature.
    public static void EmitTypeParameterDefaults(IReadOnlyList<string> names, IReadOnlyList<TypeName?> defaults,
        ModuleEntity entity, ModuleDef module)
    {
        if (defaults.All(type => type is null))
        {
            return;
        }

        var imported = module.Resolver.Import(typeof(Socordia.Core.CompilerService.TypeParameterDefaultAttribute));
        var constructor = imported.FindMethod(".ctor", new MethodSig(PrimType.Void, [PrimType.String, PrimType.String]));

        for (var index = 0; index < defaults.Count; index++)
        {
            if (defaults[index] is not { } defaultType)
            {
                continue;
            }

            entity.GetCustomAttribs(false).Add(new CustomAttrib(constructor,
                [names[index], defaultType.ToString()]));
        }
    }

    // The annotations of a type are emitted once every type and member exists, so an attribute class declared further
    // down the file, or in the same file after the annotated type, is already complete when it is read.
    public static readonly List<Action> DeferredAnnotations = [];

    public static void EmitAnnotationsLater(Declaration declaration, ModuleEntity entity) =>
        DeferredAnnotations.Add(() => EmitAnnotations(declaration, entity));

    public static void EmitAnnotations(Declaration declaration, ModuleEntity entity, bool isModuleInitializerTarget = false)
    {
        foreach (var annotation in declaration.Annotations)
        {
            // `@ModuleInitializer` names an attribute of the runtime, which the compilation's scope does not hold, so
            // the emitter would fail to resolve it by name. CollectFunctionsListener attaches it instead, and reports
            // it anywhere else, where nothing would call the declaration.
            if (IsModuleInitializer(annotation))
            {
                if (isModuleInitializerTarget)
                {
                    continue;
                }

                // The annotation is held in the declaration's properties, not among its children, so an error on the
                // annotation itself would never reach the message list: it goes on the declaration.
                declaration.AddError("`@ModuleInitializer` belongs on a free function.");
                continue;
            }

            EmitAnnotation(annotation, entity, declaration);
        }
    }

    // Whether the annotation is `@ModuleInitializer`, with or without the `Attribute` suffix and namespace.
    public static bool IsModuleInitializer(Annotation annotation)
    {
        return annotation.Is("ModuleInitializer");
    }

    // The last segment of an annotation's name: a simple name holds its text in a property, a qualified name keeps
    // its segments as children, and there the last one is the attribute's own name.
    private static AstNode LastNameSegment(Annotation annotation)
    {
        return annotation.Name is QualifiedTypeName { Children.Count: > 0 } qualified
            ? qualified.Children.Last!
            : annotation.Name;
    }

    public static string GenerateIdentifier()
    {
        var sb = new StringBuilder();
        sb.Append("<tmp>_");

        const string ALPHABET = "abcdefhijklmnopqrstABCDEFGHIJKLMNOPQRSTUVWXYZ&%$";
        var random = new Random();

        for (var i = 0; i < random.Next(5, 9); i++)
        {
            sb.Append(ALPHABET[random.Next(ALPHABET.Length)]);
        }

        return sb.ToString();
    }
}
