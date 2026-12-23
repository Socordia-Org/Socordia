using System.Collections.Generic;

namespace Socordia.Semantics.Types;

/// <summary>
/// Maps compiler primitive type names, CLR types and runtime values in both directions.
/// </summary>
public static class PrimitiveTypeNames
{
    private static readonly Dictionary<string, PrimitiveTypeKind> Names = new(StringComparer.Ordinal)
    {
        ["obj"] = PrimitiveTypeKind.Object,
        ["none"] = PrimitiveTypeKind.None,
        ["bool"] = PrimitiveTypeKind.Bool,
        ["u8"] = PrimitiveTypeKind.U8,
        ["u16"] = PrimitiveTypeKind.U16,
        ["u32"] = PrimitiveTypeKind.U32,
        ["u64"] = PrimitiveTypeKind.U64,
        ["i8"] = PrimitiveTypeKind.I8,
        ["i16"] = PrimitiveTypeKind.I16,
        ["i32"] = PrimitiveTypeKind.I32,
        ["i64"] = PrimitiveTypeKind.I64,
        ["f16"] = PrimitiveTypeKind.F16,
        ["f32"] = PrimitiveTypeKind.F32,
        ["f64"] = PrimitiveTypeKind.F64,
        ["char"] = PrimitiveTypeKind.Char,
        ["string"] = PrimitiveTypeKind.String,
        ["decimal"] = PrimitiveTypeKind.Decimal
    };

    private static readonly Dictionary<PrimitiveTypeKind, Type> ClrTypes = new()
    {
        [PrimitiveTypeKind.Object] = typeof(object),
        [PrimitiveTypeKind.None] = typeof(void),
        [PrimitiveTypeKind.Bool] = typeof(bool),
        [PrimitiveTypeKind.U8] = typeof(byte),
        [PrimitiveTypeKind.U16] = typeof(ushort),
        [PrimitiveTypeKind.U32] = typeof(uint),
        [PrimitiveTypeKind.U64] = typeof(ulong),
        [PrimitiveTypeKind.I8] = typeof(sbyte),
        [PrimitiveTypeKind.I16] = typeof(short),
        [PrimitiveTypeKind.I32] = typeof(int),
        [PrimitiveTypeKind.I64] = typeof(long),
        [PrimitiveTypeKind.F16] = typeof(Half),
        [PrimitiveTypeKind.F32] = typeof(float),
        [PrimitiveTypeKind.F64] = typeof(double),
        [PrimitiveTypeKind.Char] = typeof(char),
        [PrimitiveTypeKind.String] = typeof(string),
        [PrimitiveTypeKind.Decimal] = typeof(decimal)
    };

    private static readonly Dictionary<PrimitiveTypeKind, string> NamesByKind = CreateNamesByKind();

    // Keyed by full name rather than Type identity so types from a MetadataLoadContext resolve as well.
    private static readonly Dictionary<string, string> NamesByClrTypeName = CreateNamesByClrTypeName();

    private static readonly Dictionary<string, Type> ClrTypesByClrName = CreateClrTypesByClrName();

    private static Dictionary<PrimitiveTypeKind, string> CreateNamesByKind()
    {
        var names = new Dictionary<PrimitiveTypeKind, string>();

        foreach (var (name, kind) in Names)
            names[kind] = name;

        return names;
    }

    private static Dictionary<string, string> CreateNamesByClrTypeName()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (name, kind) in Names)
        {
            names[ClrTypes[kind].FullName!] = name;
        }

        return names;
    }

    private static Dictionary<string, Type> CreateClrTypesByClrName()
    {
        var types = new Dictionary<string, Type>(StringComparer.Ordinal);

        foreach (var type in ClrTypes.Values)
        {
            types[type.FullName!] = type;
            types[type.Name] = type;
        }

        return types;
    }

    /// <summary>
    /// Gets the primitive kind for a written primitive name.
    /// </summary>
    /// <param name="name">The primitive name, such as <c>i32</c>.</param>
    /// <param name="kind">The matching primitive kind when the name is known.</param>
    public static bool TryGetKind(string name, out PrimitiveTypeKind kind) => Names.TryGetValue(name, out kind);

    /// <summary>
    /// Gets the written primitive name for a primitive kind.
    /// </summary>
    /// <param name="kind">The primitive kind.</param>
    /// <param name="name">The primitive name when the kind is known.</param>
    public static bool TryGetName(PrimitiveTypeKind kind, out string name) => NamesByKind.TryGetValue(kind, out name!);

    /// <summary>
    /// Checks whether a name is a primitive type name.
    /// </summary>
    /// <param name="name">The name to check.</param>
    public static bool IsPrimitive(string name) => Names.ContainsKey(name);

    /// <summary>
    /// Gets the CLR type for a written primitive name.
    /// </summary>
    /// <param name="name">The primitive name, such as <c>i32</c>.</param>
    /// <param name="type">The matching CLR type when the name is known.</param>
    public static bool TryGetClrType(string name, out Type type)
    {
        if (TryGetKind(name, out var kind) && ClrTypes.TryGetValue(kind, out type!))
            return true;

        type = null!;
        return false;
    }

    /// <summary>
    /// Gets the short CLR type name for a written primitive name, or the original name when it is unknown.
    /// </summary>
    /// <param name="name">The primitive name.</param>
    public static string ClrTypeName(string name) =>
        TryGetClrType(name, out var type) ? type.Name : name;

    /// <summary>
    /// Gets the CLR type for a CLR full name or short name.
    /// </summary>
    /// <param name="name">The CLR type name.</param>
    /// <param name="type">The matching CLR type when the name is known.</param>
    public static bool TryGetClrTypeByClrName(string name, out Type type) =>
        ClrTypesByClrName.TryGetValue(name, out type!);

    /// <summary>
    /// Gets the Socordia primitive name for a CLR type.
    /// </summary>
    /// <param name="clrType">The CLR type.</param>
    /// <param name="name">The primitive name when the CLR type is mapped.</param>
    public static bool TryGetName(Type clrType, out string name) =>
        TryGetMappedName(clrType, out name);

    /// <summary>
    /// Checks whether a CLR type is a mapped or native primitive.
    /// </summary>
    /// <param name="clrType">The CLR type to check.</param>
    public static bool IsPrimitiveClrType(Type clrType) =>
        TryGetMappedName(clrType, out _) || clrType.IsPrimitive;

    /// <summary>
    /// Gets the Socordia primitive name for a non-null runtime value, or <see langword="null"/> when its type is not
    /// mapped.
    /// </summary>
    /// <param name="value">The runtime value to inspect.</param>
    public static string? NameOfValue(object? value) =>
        value is not null && TryGetMappedName(value.GetType(), out var name) ? name : null;

    private static bool TryGetMappedName(Type clrType, out string name)
    {
        if (clrType.FullName is { } fullName)
            return NamesByClrTypeName.TryGetValue(fullName, out name!);

        name = null!;
        return false;
    }
}
