using Cilica.AsmIO;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Symbols;
using Socordia.Semantics.Types;

namespace Socordia.Semantics.Bridging;

// Translates between the semantic type symbols and the compiler's Cilica type descriptions. The compiler resolves
// names to Cilica types, the language server binds source text to symbols; this table keeps the conversion in one place.
public static class TypeBridge
{
    private const string AnnotationNamespace = "Socordia.Core.CompilerService";

    private static readonly Dictionary<PrimitiveTypeKind, PrimType> PrimTypes = new()
    {
        [PrimitiveTypeKind.Object] = PrimType.Object,
        [PrimitiveTypeKind.None] = PrimType.Void,
        [PrimitiveTypeKind.Bool] = PrimType.Bool,
        [PrimitiveTypeKind.U8] = PrimType.Byte,
        [PrimitiveTypeKind.U16] = PrimType.UInt16,
        [PrimitiveTypeKind.U32] = PrimType.UInt32,
        [PrimitiveTypeKind.U64] = PrimType.UInt64,
        [PrimitiveTypeKind.I8] = PrimType.SByte,
        [PrimitiveTypeKind.I16] = PrimType.Int16,
        [PrimitiveTypeKind.I32] = PrimType.Int32,
        [PrimitiveTypeKind.I64] = PrimType.Int64,
        [PrimitiveTypeKind.F32] = PrimType.Single,
        [PrimitiveTypeKind.F64] = PrimType.Double,
        [PrimitiveTypeKind.Char] = PrimType.Char,
        [PrimitiveTypeKind.String] = PrimType.String
    };

    private static readonly Dictionary<TypeKind, PrimitiveTypeKind> Kinds = CreateKinds();

    // `f16` and `decimal` are runtime types rather than Cilica primitives, so they have no entry here.
    public static bool TryGetPrimType(string name, out PrimType type)
    {
        if (PrimitiveTypeNames.TryGetKind(name, out var kind) && PrimTypes.TryGetValue(kind, out type!))
            return true;

        type = null!;
        return false;
    }

    // Declared types, specifications and generic parameters also report `TypeKind.Object`, so only primitive
    // descriptions may map to a primitive name.
    public static bool TryGetPrimitiveName(TypeDesc type, out string name)
    {
        if (type is PrimType && Kinds.TryGetValue(type.Kind, out var kind) && PrimitiveTypeNames.TryGetName(kind, out name!))
            return true;

        name = "";
        return false;
    }

    // The semantic symbol for a compiler type: a primitive by its Socordia name, a source or library type by its
    // source name and kind, and a composed type by the form source writes it in.
    public static TypeSymbol ToSymbol(TypeDesc type)
    {
        if (TryGetPrimitiveName(type, out var primitive))
            return new TypeSymbol(primitive, TypeSymbolKind.Primitive);

        switch (type)
        {
            case ByrefType byref:
                return ToSymbol(byref.ElemType);
            case ArrayType array:
                return new TypeSymbol($"{ToSymbol(array.ElemType).Display}[]");
            case MDArrayType array:
                return new TypeSymbol($"{ToSymbol(array.ElemType).Display}[{new string(',', array.Rank - 1)}]");
            case PointerType pointer:
                return new TypeSymbol($"{ToSymbol(pointer.ElemType).Display}*");
            case GenericParamType parameter:
                return new TypeSymbol(parameter.Name);
            case TypeSpec { Definition: { } definition } spec:
            {
                var arguments = spec.GenericParams.Select(ToSymbol).ToList();
                var display = $"{NameOf(definition)}<{string.Join(", ", arguments.Select(argument => argument.Display))}>";
                return SymbolFor(display, definition, arguments);
            }
            case TypeDef definition:
                return SymbolFor(NameOf(definition), definition);
        }

        return new TypeSymbol(type.Name, TypeSymbolKind.Unknown, type.Namespace);
    }

    private static TypeSymbol SymbolFor(string display, TypeDef definition, IReadOnlyList<TypeSymbol>? arguments = null) =>
        new(display, KindOf(definition), definition.Namespace, definition.Module?.AsmName?.Name, arguments);

    private static string NameOf(TypeDef definition)
    {
        var name = TypeNameSyntax.StripArity(definition.Name);
        return definition.IsNested && definition.DeclaringType is { } declaring
            ? $"{NameOf(declaring)}.{name}"
            : name;
    }

    private static TypeSymbolKind KindOf(TypeDef definition)
    {
        var attributes = definition.GetCustomAttribs(false);

        if (attributes.Any(attribute => attribute.Type is { Namespace: AnnotationNamespace, Name: "MeasureAttribute" }))
            return TypeSymbolKind.Unit;

        if (attributes.Any(attribute => attribute.Type is { Namespace: AnnotationNamespace, Name: "MixinAttribute" }))
            return TypeSymbolKind.Mixin;

        if (definition.IsEnum)
            return TypeSymbolKind.Enum;

        if (definition.IsInterface)
            return TypeSymbolKind.Interface;

        return definition.IsValueType ? TypeSymbolKind.Struct : TypeSymbolKind.Class;
    }

    private static Dictionary<TypeKind, PrimitiveTypeKind> CreateKinds()
    {
        var kinds = new Dictionary<TypeKind, PrimitiveTypeKind>();

        foreach (var (kind, type) in PrimTypes)
            kinds[type.Kind] = kind;

        return kinds;
    }
}
