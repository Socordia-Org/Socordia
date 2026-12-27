using Cilica.AsmIO;
using System.Reflection;
using Socordia.Semantics.Types;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Shared conversion and assignability rules for storing a value where another type is expected: call arguments,
/// fields and locals. Implicit conversions are numeric widening, boxing into <c>obj</c>, reference conversion from a
/// derived type to a base or interface, variance, arrays seen as generic sequences and member values wrapped into a
/// disjunction. Narrowing numbers, user-defined implicit operators and unboxing remain explicit.
/// </summary>
public static class ConversionRules
{
    public const string ImmutableArrayNamespace = "System.Collections.Immutable";
    public const string ImmutableArrayMetadataName = "ImmutableArray`1";

    /// <summary>
    /// Whether a type definition is <c>System.Collections.Immutable.ImmutableArray&lt;T&gt;</c>.
    /// </summary>
    /// <param name="definition">The type definition to test.</param>
    public static bool IsImmutableArrayDefinition(TypeDef definition) =>
        definition.Namespace == ImmutableArrayNamespace && definition.Name == ImmutableArrayMetadataName;

    /// <summary>
    /// Recognizes an <c>ImmutableArray&lt;T&gt;</c> specification and returns its element type.
    /// </summary>
    /// <param name="type">The type description to inspect.</param>
    /// <param name="element">The element type when the type is an immutable array.</param>
    public static bool IsImmutableArray(TypeDesc type, out TypeDesc element)
    {
        if (type is TypeSpec { Definition: { } definition } spec
            && IsImmutableArrayDefinition(definition)
            && spec.GenericParams.Count == 1)
        {
            element = spec.GenericParams[0];
            return true;
        }

        element = null!;
        return false;
    }

    /// <summary>
    /// Builds <c>ImmutableArray&lt;T&gt;</c> for an element type, or returns <see langword="null"/> when the BCL
    /// definition cannot be loaded.
    /// </summary>
    /// <param name="element">The element type.</param>
    /// <param name="module">The module whose resolver imports the BCL definition.</param>
    public static TypeDesc? ImmutableArrayOf(TypeDesc element, ModuleDef module)
    {
        TypeDesc? definition = module.Resolver.FindType($"{ImmutableArrayNamespace}.{ImmutableArrayMetadataName}");
        if (definition is null)
        {
            try
            {
                definition = module.Resolver.Import(typeof(System.Collections.Immutable.ImmutableArray<>));
            }
            catch (Exception)
            {
                definition = null;
            }
        }

        return definition is TypeDef generic && generic.GenericParams.Length == 1
            ? generic.GetSpec([element])
            : null;
    }

    /// <summary>
    /// Whether a user-defined <c>implicit</c> conversion from <paramref name="from"/> to <paramref name="target"/> is
    /// declared on either type.
    /// </summary>
    public static bool HasUserImplicitConversion(TypeDesc from, TypeDesc target) =>
        FindUserConversion(from, target, allowExplicit: false) is not null;

    /// <summary>
    /// Finds a user-defined conversion operator from <paramref name="from"/> to <paramref name="target"/>, declared on the
    /// target or on the source. It is a public static method with one parameter of the source type that returns the
    /// target type. With <paramref name="allowExplicit"/>, an <c>explicit</c> operator counts too.
    /// </summary>
    public static MethodDesc? FindUserConversion(TypeDesc from, TypeDesc target, bool allowExplicit)
    {
        var names = allowExplicit ? new[] { "op_Implicit", "op_Explicit" } : new[] { "op_Implicit" };

        foreach (var owner in new[] { target, from })
        {
            // A primitive type declares no methods, so it cannot be the owner of a conversion.
            if (owner is not TypeDefOrSpec)
            {
                continue;
            }

            foreach (var method in owner.Methods)
            {
                if (!method.IsStatic || !method.IsPublic || !method.Attribs.HasFlag(MethodAttributes.SpecialName)
                    || !names.Contains(method.Name.ToString()) || method.ParamSig.Count != 1)
                {
                    continue;
                }

                if (method.ParamSig[0].Type == from && method.ReturnType == target)
                {
                    return method;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a value of <paramref name="from"/> can be stored in a place expecting <paramref name="target"/>.
    /// </summary>
    /// <param name="from">The type of the value.</param>
    /// <param name="target">The type the destination expects.</param>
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
        if (target is TypeDef union && DisjunctionTypeRules.IsAnonymousUnion(union)
            && DisjunctionTypeRules.Accepts(union, from))
        {
            return true;
        }

        // A declared union accepts a value of one of its case types, through the constructor of that case.
        if (DeclaredUnionRules.Accepts(target, from))
        {
            return true;
        }

        // A user-defined implicit conversion, declared on the target or on the source type.
        if (HasUserImplicitConversion(from, target))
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

        // A mutable CLR array is the backing store of an immutable array, so a `mut T[]` value fits `T[]`.
        if (from is ArrayType backing && IsImmutableArray(target, out var immutableElement)
            && backing.ElemType == immutableElement)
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
        return from is TypeDefOrSpec declared
               && ((!declared.IsValueType && declared.Inherits(target)) || Implements(declared, target));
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

    /// <summary>
    /// Whether a type definition is one of the generic sequence interfaces that a one-dimensional array implements
    /// through its element type.
    /// </summary>
    /// <param name="definition">The type definition to test.</param>
    public static bool IsArraySequence(TypeDef definition) =>
        definition.Namespace == "System.Collections.Generic"
        && definition.Name is "IEnumerable`1" or "ICollection`1" or "IList`1" or "IReadOnlyCollection`1"
            or "IReadOnlyList`1";

    /// <summary>
    /// Whether the type or one of its bases declares the target interface, directly or through an inherited interface.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <param name="target">The interface type to look for.</param>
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

    /// <summary>
    /// Whether a number of one type fits a wider numeric type without losing information, using the implicit numeric
    /// conversions of C#.
    /// </summary>
    /// <param name="from">The source type.</param>
    /// <param name="target">The destination type.</param>
    public static bool IsWidening(TypeDesc from, TypeDesc target) =>
        (from is PrimType src && IsNumeric(src) && target is PrimType dst && IsNumeric(dst)
            && Widens(src.Kind, dst.Kind))
        || IsIntegerIntoDecimal(from, target);

    // An integer fits a `decimal` without losing information, as in C#. The way back is explicit only. `decimal` is a
    // runtime type rather than a primitive, so it is recognized by its definition.
    private static bool IsIntegerIntoDecimal(TypeDesc from, TypeDesc target) =>
        target is TypeDefOrSpec { Namespace: "System", Name: "Decimal" }
        && from is PrimType { Kind: TypeKind.SByte or TypeKind.Byte or TypeKind.Int16 or TypeKind.UInt16
            or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 };

    /// <summary>
    /// Whether a widening numeric conversion can be emitted by the runtime backend. Unsigned source types only widen
    /// to floating-point types because the backend does not emit a zero extension into a wider integer.
    /// </summary>
    /// <param name="from">The source primitive type.</param>
    /// <param name="target">The destination primitive type.</param>
    public static bool CanEmitWidening(PrimType from, PrimType target) =>
        !IsUnsigned(from) || target.StackType == StackType.Float;

    /// <summary>
    /// Whether a type is a reference type: a class, an interface, a delegate, an array or the primitive
    /// <c>string</c>.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    public static bool IsReference(TypeDesc type) => type switch
    {
        PrimType primitive => primitive.Kind == TypeKind.String,
        TypeDefOrSpec declared => !declared.IsValueType,
        ArrayType => true,
        _ => false
    };

    /// <summary>
    /// Whether a value type reaches <c>obj</c> only through a box.
    /// </summary>
    /// <param name="from">The type of the value.</param>
    /// <param name="target">The destination type.</param>
    public static bool IsBoxing(TypeDesc from, TypeDesc target)
    {
        if (target == PrimType.Object)
        {
            return from switch
            {
                PrimType primitive => primitive.IsValueType,
                TypeDefOrSpec declared => declared.IsValueType,
                _ => false
            };
        }

        return target is TypeDefOrSpec { IsInterface: true } targetInterface
               && from is TypeDefOrSpec declaredValue
               && declaredValue.IsValueType
               && Implements(declaredValue, targetInterface);
    }

    /// <summary>
    /// The numeric type both operands of an arithmetic operator are widened to, or <see langword="null"/> when there
    /// is no common type the backend can produce. Two integers are never promoted to a floating-point type.
    /// </summary>
    /// <param name="left">The type of the left operand.</param>
    /// <param name="right">The type of the right operand.</param>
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

    /// <summary>
    /// Whether a primitive type is one of the numeric types of the language.
    /// </summary>
    /// <param name="type">The primitive type to inspect.</param>
    public static bool IsNumeric(PrimType type) => type.Kind is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16
        or TypeKind.UInt16 or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64
        or TypeKind.Single or TypeKind.Double;

    private static bool IsInteger(TypeKind kind) => kind is TypeKind.SByte or TypeKind.Byte or TypeKind.Int16
        or TypeKind.UInt16 or TypeKind.Int32 or TypeKind.UInt32 or TypeKind.Int64 or TypeKind.UInt64;

    /// <summary>
    /// Whether a primitive type is an unsigned integer that widens with a zero extension.
    /// </summary>
    /// <param name="type">The primitive type to inspect.</param>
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
