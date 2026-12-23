using Cilica.AsmIO;
using System.Reflection;

namespace SocordiaC.Compilation;

// Decides whether a value of one type can be stored where another type is expected: an argument of a call, a field, a
// local variable. Three conversions are implicit and are emitted by `Utils.ConvertTo`: a widening number, a box into
// `obj`, and a reference of a derived type where the base is expected. Everything else — a narrowing number, a call to
// an `implicit` operator, an unbox — stays an error, so a mismatch is reported where it is written instead of failing
// IR verification afterwards.
public static class ImplicitTypeCastTable
{
    // `from` is the type of the value, `target` the one the place expects. Both are `TypeDesc`, because a primitive is
    // not a `TypeDef`.
    public static bool CanAssignTo(TypeDesc from, TypeDesc target) =>
        CanAssignTo(from, target, new HashSet<(TypeDesc, TypeDesc)>());

    private static bool CanAssignTo(TypeDesc from, TypeDesc target, HashSet<(TypeDesc, TypeDesc)> visited)
    {
        if (from == target)
        {
            return true;
        }

        if (!visited.Add((from, target)))
        {
            return false;
        }

        // A disjunction parameter accepts each member value, wrapping it with the matching union constructor.
        if (target is TypeDef union && DisjunctionTypes.IsUnion(union) && DisjunctionTypes.Accepts(union, from))
        {
            return true;
        }

        if (IsWidening(from, target))
        {
            // A widening the backend cannot emit is not offered at all: it would fail while emitting instead of being
            // reported as a mismatch while compiling.
            return from is PrimType source && target is PrimType destination
                && CanEmitWidening(source, destination);
        }

        if (IsBoxing(from, target))
        {
            return true;
        }

        // Every reference fits `obj`, including a `string`, which is a primitive and not a `TypeDef`.
        if (target == PrimType.Object && IsReference(from))
        {
            return true;
        }

        // An array is a sequence of its element type: `i32[]` fits `IEnumerable<i32>`, and a covariant sequence also
        // accepts an array of a derived reference type.
        if (from is ArrayType array && target is TypeSpec sequence && IsArraySequence(sequence.Definition))
        {
            if (sequence.GenericParams.Count != 1)
            {
                return false;
            }

            var element = sequence.GenericParams[0];
            if (element == array.ElemType)
            {
                return true;
            }

            return sequence.Definition.GenericParams.Length == 1
                   && sequence.Definition.GenericParams[0].Attribs.HasFlag(GenericParameterAttributes.Covariant)
                   && IsReference(array.ElemType) && IsReference(element)
                   && CanAssignTo(array.ElemType, element, visited);
        }

        // Declaration-site variance: `I<Derived>` fits `I<Base>` for an `out` parameter, `I<Base>` fits `I<Derived>` for
        // an `in` parameter.
        if (IsVariantAssignable(from, target, visited))
        {
            return true;
        }

        // A derived type fits the base it derives from: `MemoryStream` into a `Stream` parameter. An interface is not
        // part of that chain, so it is looked for in the interface list of the type and of its bases. A generic type is
        // a `TypeSpec`, which carries its substituted bases and interfaces itself.
        return from is TypeDefOrSpec declared && !declared.IsValueType
               && (declared.Inherits(target) || Implements(declared, target));
    }

    private static bool IsVariantAssignable(TypeDesc source, TypeDesc target, HashSet<(TypeDesc, TypeDesc)> visited)
    {
        if (source is not TypeDefOrSpec sourceType || target is not TypeDefOrSpec targetType
            || sourceType.IsValueType || targetType.IsValueType)
        {
            return false;
        }

        var sourceDefinition = sourceType is TypeSpec sourceSpec ? sourceSpec.Definition : (TypeDef)sourceType;
        var targetDefinition = targetType is TypeSpec targetSpec ? targetSpec.Definition : (TypeDef)targetType;

        if (sourceDefinition != targetDefinition || (!sourceDefinition.IsInterface && !IsDelegate(sourceDefinition)))
        {
            return false;
        }

        var parameters = sourceDefinition.GenericParams;
        if (parameters.Length == 0 || sourceType.GenericParams.Count != targetType.GenericParams.Count
                                   || parameters.Length != sourceType.GenericParams.Count)
        {
            return false;
        }

        for (var index = 0; index < parameters.Length; index++)
        {
            var sourceArgument = sourceType.GenericParams[index];
            var targetArgument = targetType.GenericParams[index];

            if (sourceArgument == targetArgument)
            {
                continue;
            }

            // Variance only applies to reference types, and not to open type parameters.
            if (!IsReference(sourceArgument) || !IsReference(targetArgument)
                || sourceArgument is GenericParamType || targetArgument is GenericParamType)
            {
                return false;
            }

            var variance = parameters[index].Attribs;
            if (variance.HasFlag(GenericParameterAttributes.Covariant))
            {
                if (!CanAssignTo(sourceArgument, targetArgument, visited))
                {
                    return false;
                }
            }
            else if (variance.HasFlag(GenericParameterAttributes.Contravariant))
            {
                if (!CanAssignTo(targetArgument, sourceArgument, visited))
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDelegate(TypeDef definition) =>
        definition.BaseType is { } baseType
        && baseType.Namespace == "System"
        && baseType.Name == "MulticastDelegate";

    // The generic interfaces a one-dimensional array implements through its element type.
    public static bool IsArraySequence(TypeDef definition) =>
        definition.Namespace == "System.Collections.Generic"
        && definition.Name is "IEnumerable`1" or "ICollection`1" or "IList`1" or "IReadOnlyCollection`1"
            or "IReadOnlyList`1";

    // True when the type or one of its bases declares the interface, directly or through an inherited interface.
    public static bool Implements(TypeDesc type, TypeDesc target) =>
        Implements(type, target, new HashSet<TypeDesc>(ReferenceEqualityComparer.Instance),
            new HashSet<(TypeDesc, TypeDesc)>());

    private static bool Implements(TypeDesc type, TypeDesc target, HashSet<TypeDesc> visited,
        HashSet<(TypeDesc, TypeDesc)> variants)
    {
        if (type is not TypeDefOrSpec current || !visited.Add(current))
        {
            return false;
        }

        foreach (var item in current.Interfaces)
        {
            if (item == target
                || (item is not TypeSpec && target is not TypeSpec
                    && item.Name == target.Name && item.Namespace == target.Namespace)
                || IsVariantAssignable(item, target, variants)
                || Implements(item, target, visited, variants))
            {
                return true;
            }
        }

        return current.BaseType is { } baseType && Implements(baseType, target, visited, variants);
    }

    // A number of one type fits a wider one without losing anything. The table below is the implicit numeric
    // conversion of C#.
    public static bool IsWidening(TypeDesc from, TypeDesc target) =>
        from is PrimType src && IsNumeric(src) && target is PrimType dst && IsNumeric(dst)
        && Widens(src.Kind, dst.Kind);

    // A widening the runtime backend can actually emit. A signed number reaches any wider type: a sign extension, a
    // float conversion. An unsigned one reaches a float as well, but the zero extension into a wider integer is not
    // supported by the backend, so `u8`, `u16` and `u32` stop at the floats.
    public static bool CanEmitWidening(PrimType from, PrimType target) =>
        !IsUnsigned(from) || target.StackType == StackType.Float;

    // A reference type: a class, an interface, a delegate or an array, and the primitive `string`. A value type is not one.
    public static bool IsReference(TypeDesc type) => type switch
    {
        PrimType primitive => primitive.Kind == TypeKind.String,
        TypeDefOrSpec declared => !declared.IsValueType,
        ArrayType => true,
        _ => false
    };

    // A value type reaches `obj` only through a box, which `Utils.ConvertTo` emits.
    public static bool IsBoxing(TypeDesc from, TypeDesc target) =>
        target == PrimType.Object && from switch
        {
            PrimType primitive => primitive.IsValueType,
            TypeDefOrSpec declared => declared.IsValueType,
            _ => false
        };

    // The type both operands of an arithmetic operator are widened to, so `i64 + i32` adds two `i64`. Null when the
    // two types have no common type the backend can produce, in which case the operator applies no promotion at all.
    public static PrimType? CommonNumericType(PrimType left, PrimType right)
    {
        if (!IsNumeric(left) || !IsNumeric(right))
        {
            return null;
        }

        if (left == right)
        {
            return left;
        }

        // The narrowest type both operands fit, which is the result type C# would pick for the same pair. A candidate
        // one operand cannot actually be converted to is skipped, so the promotion never asks for what cannot be
        // emitted. Two integers never become a float: that would lose precision silently instead of reporting a pair
        // the compiler cannot combine.
        var integersOnly = IsInteger(left.Kind) && IsInteger(right.Kind);

        foreach (var candidate in PromotionOrder)
        {
            if (integersOnly && !IsInteger(candidate.Kind))
            {
                continue;
            }

            if (Holdable(left.Kind, candidate.Kind) && Holdable(right.Kind, candidate.Kind))
            {
                return candidate;
            }
        }

        return null;
    }

    // The numeric types from the narrowest to the widest. A promotion picks the first one that holds both operands, so
    // `i32 + i64` stays an `i64` and only one of them has to be converted.
    private static readonly PrimType[] PromotionOrder =
    [
        PrimType.SByte, PrimType.Byte, PrimType.Int16, PrimType.UInt16,
        PrimType.Int32, PrimType.UInt32, PrimType.Int64, PrimType.UInt64,
        PrimType.Single, PrimType.Double
    ];

    // One operand keeps its value where the candidate is the same type; otherwise it has to be a widening the backend
    // can emit as well.
    private static bool Holdable(TypeKind from, TypeKind to) =>
        from == to || (Widens(from, to) && (!IsUnsignedKind(from) || to is TypeKind.Single or TypeKind.Double));

    public static bool IsNumeric(PrimType type) => type.Kind is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16
        or TypeKind.UInt16 or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64
        or TypeKind.Single or TypeKind.Double;

    private static bool IsInteger(TypeKind kind) => kind is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16
        or TypeKind.UInt16 or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64;

    // A source that is unsigned reaches a wider type with a zero extension; a signed one is sign extended.
    public static bool IsUnsigned(PrimType type) => IsUnsignedKind(type.Kind);

    private static bool IsUnsignedKind(TypeKind kind) =>
        kind is TypeKind.Byte or TypeKind.UInt16 or TypeKind.UInt32 or TypeKind.UInt64;

    // `char` is left out on purpose: it is not one of the numeric types of the language, so it is not converted.
    private static bool Widens(TypeKind from, TypeKind to) => to switch
    {
        TypeKind.Int16 => from is TypeKind.SByte or TypeKind.Byte,
        TypeKind.UInt16 => from is TypeKind.Byte,
        TypeKind.Int32 => from is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16 or TypeKind.UInt16,
        TypeKind.UInt32 => from is TypeKind.Byte or TypeKind.UInt16,
        TypeKind.Int64 => from is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16 or TypeKind.UInt16
            or TypeKind.Int32 or TypeKind.UInt32,
        TypeKind.UInt64 => from is TypeKind.Byte or TypeKind.UInt16 or TypeKind.UInt32,
        TypeKind.Single => from is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16 or TypeKind.UInt16
            or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64,
        TypeKind.Double => from is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16 or TypeKind.UInt16
            or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64 or TypeKind.Single,
        _ => false
    };
}