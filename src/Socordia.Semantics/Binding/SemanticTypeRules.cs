using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Symbols;
using Socordia.Semantics.Types;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Shared exact-match, assignability and <c>params</c>-element rules over semantic <see cref="TypeSymbol"/> values,
/// reusing the primitive widening, boxing and array-sequence rules of <see cref="ConversionRules"/>.
/// </summary>
public static class SemanticTypeRules
{
    /// <summary>
    /// Extracts the element type symbol of a <c>params</c> array type (preferring structured
    /// <see cref="TypeSymbol.TypeArguments"/> and CLR array metadata, falling back to display text for legacy callers).
    /// </summary>
    /// <param name="type">The parameter type symbol to inspect.</param>
    /// <param name="element">The array element type symbol when <paramref name="type"/> is an array.</param>
    public static bool TryGetParamsElementType(TypeSymbol type, out TypeSymbol element)
    {
        if (TryGetArrayInfo(type, out var info))
        {
            element = info.Element;
            return true;
        }

        element = type;
        return false;
    }

    /// <summary>
    /// Checks whether a source type symbol matches a target type symbol exactly (without implicit conversions).
    /// Constructed generic types compare both their definition and type arguments rather than only the open CLR
    /// definition handle.
    /// </summary>
    /// <param name="source">The argument type symbol.</param>
    /// <param name="target">The parameter type symbol.</param>
    public static bool IsExact(TypeSymbol source, TypeSymbol target)
    {
        if (TryGetPrimitiveKind(source, out var srcPrimitive) && TryGetPrimitiveKind(target, out var dstPrimitive))
            return srcPrimitive == dstPrimitive;

        var srcIsArray = TryGetArrayInfo(source, out var srcArray);
        var dstIsArray = TryGetArrayInfo(target, out var dstArray);
        if (srcIsArray || dstIsArray)
        {
            return srcIsArray && dstIsArray
                   && srcArray.IsMutable == dstArray.IsMutable
                   && srcArray.Rank == dstArray.Rank
                   && IsExact(srcArray.Element, dstArray.Element);
        }

        if (source.Kind == TypeSymbolKind.Disjunction || source.Members.Count > 0
            || target.Kind == TypeSymbolKind.Disjunction || target.Members.Count > 0)
        {
            return source.Equals(target);
        }

        if (source.Declaration is not null || target.Declaration is not null)
        {
            return source.Declaration is not null && target.Declaration is not null
                   && ReferenceEquals(source.Declaration, target.Declaration)
                   && ArgumentsEqual(source, target);
        }

        if (source.ClrType is not null && target.ClrType is not null)
        {
            var srcDef = source.ClrType.IsGenericType ? source.ClrType.GetGenericTypeDefinition() : source.ClrType;
            var dstDef = target.ClrType.IsGenericType ? target.ClrType.GetGenericTypeDefinition() : target.ClrType;
            if (srcDef != dstDef)
                return false;

            if (source.TypeArguments.Count > 0 || target.TypeArguments.Count > 0)
                return ArgumentsEqual(source, target);

            return source.ClrType == target.ClrType;
        }

        return source.Equals(target);
    }

    /// <summary>
    /// Checks whether a value of <paramref name="source"/> can be passed where <paramref name="target"/> is expected,
    /// using the same primitive widening, boxing, <c>obj</c>, mutable-to-immutable array, array-sequence and
    /// exact-member disjunction rules as <see cref="ConversionRules"/>.
    /// </summary>
    /// <param name="source">The source argument type symbol.</param>
    /// <param name="target">The destination parameter type symbol.</param>
    /// <param name="isDeclaredSubtype">Optional callback checking source-declared base/interface inheritance.</param>
    /// <param name="isTypeParameter">Optional callback identifying an unconstrained callable/enclosing type parameter.</param>
    public static bool CanAssignTo(TypeSymbol source, TypeSymbol target,
        Func<TypeSymbol, TypeSymbol, bool>? isDeclaredSubtype = null,
        Func<TypeSymbol, bool>? isTypeParameter = null) =>
        CanAssignTo(source, target, isDeclaredSubtype, isTypeParameter, new HashSet<(TypeSymbol, TypeSymbol)>());

    /// <summary>
    /// Whether a type symbol represents an unbound/unresolved name that should be treated as incomplete rather than
    /// matched against <c>obj</c> or reported as a definite type mismatch.
    /// </summary>
    /// <param name="type">The type symbol to inspect.</param>
    public static bool IsUnbound(TypeSymbol type)
    {
        if (TryGetArrayInfo(type, out var array))
            return IsUnbound(array.Element);

        if (type.Kind != TypeSymbolKind.Unknown || type.Declaration is not null || type.ClrType is not null
            || type.Members.Count > 0 || type.Units.Count > 0)
            return false;

        var trimmed = type.Display.Trim();
        if (PrimitiveTypeNames.IsPrimitive(trimmed))
            return false;

        if (trimmed.StartsWith("(", StringComparison.Ordinal) && trimmed.EndsWith(")", StringComparison.Ordinal))
            return false;

        return true;
    }

    private static bool CanAssignTo(TypeSymbol source, TypeSymbol target,
        Func<TypeSymbol, TypeSymbol, bool>? isDeclaredSubtype,
        Func<TypeSymbol, bool>? isTypeParameter,
        HashSet<(TypeSymbol, TypeSymbol)> visited)
    {
        if (IsExact(source, target))
            return true;

        if (!visited.Add((source, target)))
            return false;

        // An open type parameter can stand in for a concrete argument during shape/type matching, but is never exact.
        if (isTypeParameter is not null && isTypeParameter(target))
            return true;

        // Disjunctions accept only exact members (recursively for nested disjunctions), matching DisjunctionTypeRules.
        if (target.Kind == TypeSymbolKind.Disjunction || target.Members.Count > 0)
            return AcceptsDisjunction(source, target);

        if (TryGetPrimitiveKind(source, out var srcPrimitive) && TryGetPrimitiveKind(target, out var dstPrimitive))
            return ConversionRules.CanAssignPrimitiveTo(srcPrimitive, dstPrimitive);

        // Any bound value or reference type fits `obj` (except `none`); unbound types stay unmatched/incomplete.
        if (TryGetPrimitiveKind(target, out var targetPrimitive) && targetPrimitive == PrimitiveTypeKind.Object)
        {
            if (IsUnbound(source))
                return false;

            if (TryGetPrimitiveKind(source, out var sourcePrimitive))
                return sourcePrimitive != PrimitiveTypeKind.None;

            return true;
        }

        // A mutable CLR array (`mut T[]`) fits an immutable array (`T[]`) of the same element type and rank.
        if (TryGetArrayInfo(source, out var srcArray) && TryGetArrayInfo(target, out var dstArray))
        {
            return srcArray.IsMutable && !dstArray.IsMutable
                   && srcArray.Rank == dstArray.Rank
                   && IsExact(srcArray.Element, dstArray.Element);
        }

        // A one-dimensional array fits the generic sequence interfaces (`IEnumerable<T>`, etc.).
        if (TryGetArrayInfo(source, out var seqArray) && seqArray.Rank == 1)
        {
            var targetSimple = TypeNameSyntax.LastSegment(NameText.WithoutTypeArguments(target.Display)).Trim();
            if (ConversionRules.IsArraySequenceName(targetSimple))
            {
                if (target.TypeArguments.Count == 1)
                    return IsExact(seqArray.Element, target.TypeArguments[0]);

                if (NameText.TryGetTypeArguments(target.Display, out var parsed) && parsed.Count == 1)
                    return IsExactDisplay(seqArray.Element.Display, parsed[0]);
            }
        }

        if (source.ClrType is not null && target.ClrType is not null
            && !source.ClrType.IsGenericTypeDefinition && !target.ClrType.IsGenericTypeDefinition
            && !source.ClrType.ContainsGenericParameters && !target.ClrType.ContainsGenericParameters)
        {
            try
            {
                if (target.ClrType.IsAssignableFrom(source.ClrType))
                    return true;
            }
            catch (Exception)
            {
                // Ignore reflection exceptions for incomplete or incompatible metadata types.
            }
        }

        if (isDeclaredSubtype is not null && isDeclaredSubtype(source, target))
            return true;

        return false;
    }

    private static bool AcceptsDisjunction(TypeSymbol source, TypeSymbol target)
    {
        foreach (var member in target.Members)
        {
            if (IsExact(source, member))
                return true;

            if ((member.Kind == TypeSymbolKind.Disjunction || member.Members.Count > 0)
                && AcceptsDisjunction(source, member))
                return true;
        }

        return false;
    }

    internal static bool TryGetPrimitiveKind(TypeSymbol type, out PrimitiveTypeKind kind)
    {
        if (type.ClrType is not null && PrimitiveTypeNames.TryGetName(type.ClrType, out var clrName)
            && PrimitiveTypeNames.TryGetKind(clrName, out kind))
            return true;

        var trimmed = type.Display.Trim();
        return PrimitiveTypeNames.TryGetKind(trimmed, out kind);
    }

    private static bool ArgumentsEqual(TypeSymbol left, TypeSymbol right)
    {
        if (left.TypeArguments.Count != right.TypeArguments.Count)
            return false;

        for (var index = 0; index < left.TypeArguments.Count; index++)
        {
            if (!IsExact(left.TypeArguments[index], right.TypeArguments[index]))
                return false;
        }

        return true;
    }

    private static bool IsExactDisplay(string left, string right)
    {
        var l = left.Trim();
        var r = right.Trim();
        if (string.Equals(l, r, StringComparison.Ordinal))
            return true;

        return PrimitiveTypeNames.TryGetKind(l, out var lk)
               && PrimitiveTypeNames.TryGetKind(r, out var rk)
               && lk == rk;
    }

    private readonly record struct ArrayInfo(TypeSymbol Element, bool IsMutable, int Rank);

    private static bool TryGetArrayInfo(TypeSymbol type, out ArrayInfo info)
    {
        if (type.ClrType is { IsArray: true } clrArray && clrArray.GetElementType() is { } clrElement)
        {
            var isMutable = type.Display.TrimStart().StartsWith("mut ", StringComparison.Ordinal);
            info = new ArrayInfo(TypeResolver.FromClrType(clrElement), isMutable, clrArray.GetArrayRank());
            return true;
        }

        // Prefer structured element symbols produced by TypeResolver (TypeArguments[0] + shape display) so A.Item[]
        // and B.Item[] keep their bound declaration identities instead of being conflated by text.
        if (type.Kind == TypeSymbolKind.Unknown && type.Declaration is null && type.ClrType is null
            && type.TypeArguments.Count == 1
            && TrySplitArray(type.Display, out _, out var structuredMutable, out var structuredRank))
        {
            info = new ArrayInfo(type.TypeArguments[0], structuredMutable, structuredRank);
            return true;
        }

        if (TrySplitArray(type.Display, out var elementDisplay, out var isMut, out var rank))
        {
            var element = TypeSymbol.FromName(elementDisplay,
                PrimitiveTypeNames.IsPrimitive(elementDisplay) ? TypeSymbolKind.Primitive : TypeSymbolKind.Unknown);
            info = new ArrayInfo(element, isMut, rank);
            return true;
        }

        info = default;
        return false;
    }

    private static bool TrySplitArray(string display, out string element, out bool isMutable, out int rank)
    {
        var trimmed = display.Trim();
        isMutable = false;
        rank = 0;

        if (trimmed.StartsWith("mut ", StringComparison.Ordinal))
        {
            isMutable = true;
            trimmed = trimmed["mut ".Length..].TrimStart();
        }

        var open = trimmed.LastIndexOf('[');
        if (open > 0 && trimmed.EndsWith(']'))
        {
            var content = trimmed[(open + 1)..^1];
            if (content.All(character => character == ','))
            {
                element = trimmed[..open].Trim();
                if (element.Length > 0)
                {
                    rank = content.Length + 1;
                    return true;
                }
            }
        }

        element = string.Empty;
        isMutable = false;
        rank = 0;
        return false;
    }
}
