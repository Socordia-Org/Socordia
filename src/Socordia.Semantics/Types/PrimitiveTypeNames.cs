using System.Collections.Generic;

namespace Socordia.Semantics.Types;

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

    public static bool TryGetKind(string name, out PrimitiveTypeKind kind) => Names.TryGetValue(name, out kind);

    public static bool IsPrimitive(string name) => Names.ContainsKey(name);
}
