using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Semantics.Binding;

namespace SocordiaC.Compilation;

// Which base types a tag accepts, and how a custom tag resolves its declared base type.
public static class TagRules
{
    public static bool IsInteger(TypeDesc type) =>
        type == PrimType.Byte || type == PrimType.SByte
        || type == PrimType.UInt16 || type == PrimType.Int16
        || type == PrimType.UInt32 || type == PrimType.Int32
        || type == PrimType.UInt64 || type == PrimType.Int64;

    public static bool IsSignedInteger(TypeDesc type) =>
        type == PrimType.SByte || type == PrimType.Int16 || type == PrimType.Int32 || type == PrimType.Int64;

    public static bool IsUnsignedInteger(TypeDesc type) =>
        type == PrimType.Byte || type == PrimType.UInt16 || type == PrimType.UInt32 || type == PrimType.UInt64;

    public static bool IsFloat(TypeDesc type) => type == PrimType.Single || type == PrimType.Double;

    public static bool IsDecimal(TypeDesc type) =>
        type is TypeDefOrSpec declared && declared.Namespace == "System" && declared.Name == "Decimal";

    public static bool IsString(TypeDesc type) => type == PrimType.String;

    public static bool IsValueType(TypeDesc type) => type switch
    {
        PrimType primitive => primitive.IsValueType,
        TypeDefOrSpec declared => declared.IsValueType,
        _ => false
    };

    public static bool Allows(StandardTagKind kind, TypeDesc baseType) => kind switch
    {
        StandardTagKind.NonZero or StandardTagKind.Positive =>
            IsInteger(baseType) || IsDecimal(baseType) || IsFloat(baseType),
        StandardTagKind.NonNegative or StandardTagKind.Negative or StandardTagKind.NonPositive =>
            IsSignedInteger(baseType) || IsDecimal(baseType) || IsFloat(baseType),
        StandardTagKind.Even or StandardTagKind.Odd => IsInteger(baseType),
        StandardTagKind.Finite => IsFloat(baseType),
        StandardTagKind.NonEmpty or StandardTagKind.Empty => IsString(baseType),
        StandardTagKind.NotNull => true,
        _ => false
    };

    public static bool Allows(TagDefinition tag, TypeDesc baseType, TypeDef? contextType)
    {
        if (tag.StandardKind is { } kind)
        {
            return Allows(kind, baseType);
        }

        return MatchesBaseType(tag, baseType, contextType);
    }

    public static bool MatchesBaseType(TagDefinition tag, TypeDesc baseType, TypeDef? contextType) =>
        TryBindTypeParameters(tag, baseType, contextType, out _);

    // Matches a declaration's base type against the type a tag is used on and binds its type parameters. A generic
    // declaration also matches through the base type hierarchy, so `tag not_empty<T>(value: IList<T>)` accepts a
    // `List<i32>` and binds `T` to `i32`.
    public static bool TryBindTypeParameters(TagDefinition tag, TypeDesc baseType, TypeDef? contextType,
        out TypeDesc[] arguments)
    {
        arguments = [];
        if (tag.BaseTypeName is not { } pattern)
        {
            return false;
        }

        if (contextType is null)
        {
            return false;
        }

        var bindings = new Dictionary<string, TypeDesc>(StringComparer.Ordinal);
        var matched = TryUnify(tag, pattern, baseType, contextType, bindings, traverseHierarchy: false)
                      || TryUnify(tag, pattern, baseType, contextType, bindings, traverseHierarchy: true);
        if (!matched)
        {
            return false;
        }

        if (tag.TypeParameters.Count == 0)
        {
            return true;
        }

        if (tag.TypeParameters.Any(name => !bindings.ContainsKey(name)))
        {
            return false;
        }

        arguments = [.. tag.TypeParameters.Select(name => bindings[name])];
        return true;
    }

    private static bool TryUnify(TagDefinition tag, TypeName pattern, TypeDesc actual, TypeDef contextType,
        Dictionary<string, TypeDesc> bindings, bool traverseHierarchy)
    {
        // `GenericTypeName` derives from `SimpleTypeName`, so it is checked before a plain name.
        if (pattern is ArrayTypeName array)
        {
            if (array.Dimensions == 1)
            {
                if (array.IsMutable)
                {
                    return actual is ArrayType actualArray
                           && TryUnify(tag, array.ElementType, actualArray.ElemType, contextType, bindings,
                               traverseHierarchy);
                }

                if (ConversionRules.IsImmutableArray(actual, out var immutableElement))
                {
                    return TryUnify(tag, array.ElementType, immutableElement, contextType, bindings,
                        traverseHierarchy);
                }

                return false;
            }

            if (actual is MDArrayType actualMulti && actualMulti.Rank == array.Dimensions)
            {
                return TryUnify(tag, array.ElementType, actualMulti.ElemType, contextType, bindings,
                    traverseHierarchy);
            }

            return false;
        }

        if (pattern is GenericTypeName generic)
        {
            if (!ContainsTypeParameter(generic, tag))
            {
                var concrete = Utils.GetTypeFromNodeImpl(pattern, contextType, pattern, null, null);
                return concrete is not null && (concrete == actual
                    || (traverseHierarchy && ImplicitTypeCastTable.CanAssignTo(actual, concrete)));
            }

            var arity = generic.GenericArguments.Count;
            var definition = Utils.FindGenericDefinition(contextType.Module, generic, arity);
            if (definition is null)
            {
                return false;
            }

            var instantiation = FindInstantiation(actual, definition, traverseHierarchy, []);
            if (instantiation is null || instantiation.GenericParams.Count != arity)
            {
                return false;
            }

            for (var index = 0; index < arity; index++)
            {
                if (!TryUnify(tag, generic.GenericArguments[index], instantiation.GenericParams[index], contextType,
                        bindings, traverseHierarchy))
                {
                    return false;
                }
            }

            return true;
        }

        if (pattern is SimpleTypeName simple)
        {
            if (tag.TypeParameters.Contains(simple.Name))
            {
                if (bindings.TryGetValue(simple.Name, out var bound))
                {
                    return bound == actual;
                }

                bindings[simple.Name] = actual;
                return true;
            }

            if (!ContainsTypeParameter(simple, tag))
            {
                var concrete = Utils.GetTypeFromNodeImpl(pattern, contextType, pattern, null, null);
                return concrete is not null && (concrete == actual
                    || (traverseHierarchy && ImplicitTypeCastTable.CanAssignTo(actual, concrete)));
            }

            return false;
        }

        if (!ContainsTypeParameter(pattern, tag))
        {
            var expected = Utils.GetTypeFromNodeImpl(pattern, contextType, pattern, null, null);
            return expected is not null && (expected == actual
                || (traverseHierarchy && ImplicitTypeCastTable.CanAssignTo(actual, expected)));
        }

        return false;
    }

    private static TypeDefOrSpec? FindInstantiation(TypeDesc actual, TypeDef definition, bool traverseHierarchy,
        HashSet<TypeDesc> visited)
    {
        if (actual is not TypeDefOrSpec declared || !visited.Add(declared))
        {
            return null;
        }

        if (ReferenceEquals(declared.Definition, definition))
        {
            return declared;
        }

        if (!traverseHierarchy)
        {
            return null;
        }

        if (declared.BaseType is { } baseType
            && FindInstantiation(baseType, definition, true, visited) is { } fromBase)
        {
            return fromBase;
        }

        foreach (var item in declared.Interfaces)
        {
            if (FindInstantiation(item, definition, true, visited) is { } fromInterface)
            {
                return fromInterface;
            }
        }

        return null;
    }

    private static bool ContainsTypeParameter(TypeName pattern, TagDefinition tag)
    {
        // `GenericTypeName` derives from `SimpleTypeName`, so it is checked before a plain name.
        if (pattern is GenericTypeName generic)
        {
            return generic.GenericArguments.Any(argument => ContainsTypeParameter(argument, tag));
        }

        if (pattern is ArrayTypeName array)
        {
            return ContainsTypeParameter(array.ElementType, tag);
        }

        if (pattern is SimpleTypeName simple)
        {
            return tag.TypeParameters.Contains(simple.Name);
        }

        return pattern.Children.OfType<TypeName>().Any(child => ContainsTypeParameter(child, tag));
    }
}
