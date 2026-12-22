namespace Socordia.CodeAnalysis.AST;

// The .NET names of the primitive types and the Socordia keywords they stand for. Mixin expansion, compile-time
// evaluation and the analyzer contracts all see reflected or metadata types in .NET spelling.
public static class ClrTypeNames
{
    private static readonly Dictionary<string, string> SocordiaNames = new(StringComparer.Ordinal)
    {
        ["System.Void"] = "none", ["Void"] = "none",
        ["System.Object"] = "obj", ["Object"] = "obj", ["object"] = "obj",
        ["System.Boolean"] = "bool", ["Boolean"] = "bool",
        ["System.Byte"] = "u8", ["Byte"] = "u8",
        ["System.SByte"] = "i8", ["SByte"] = "i8",
        ["System.Int16"] = "i16", ["Int16"] = "i16",
        ["System.UInt16"] = "u16", ["UInt16"] = "u16",
        ["System.Int32"] = "i32", ["Int32"] = "i32",
        ["System.UInt32"] = "u32", ["UInt32"] = "u32",
        ["System.Int64"] = "i64", ["Int64"] = "i64",
        ["System.UInt64"] = "u64", ["UInt64"] = "u64",
        ["System.Single"] = "f32", ["Single"] = "f32",
        ["System.Double"] = "f64", ["Double"] = "f64",
        ["System.Half"] = "f16", ["Half"] = "f16",
        ["System.Decimal"] = "decimal", ["Decimal"] = "decimal",
        ["System.Char"] = "char", ["Char"] = "char",
        ["System.String"] = "string", ["String"] = "string"
    };

    public static bool TryGetSocordiaName(string clrName, out string name) =>
        SocordiaNames.TryGetValue(clrName, out name!);
}
