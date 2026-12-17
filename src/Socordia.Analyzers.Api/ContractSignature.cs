using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// Helpers shared by the contract resolvers and the analyzer that compares a type with its contract.
public static class ContractSignature
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["System.Void"] = "none", ["Void"] = "none",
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
        ["System.Decimal"] = "decimal", ["Decimal"] = "decimal",
        ["System.Char"] = "char", ["Char"] = "char",
        ["System.String"] = "string", ["String"] = "string",
        ["System.Object"] = "obj", ["Object"] = "obj", ["object"] = "obj"
    };

    public static string Normalize(string type)
    {
        var compact = new string(type.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return Aliases.TryGetValue(compact, out var alias) ? alias : compact;
    }

    public static string Key(ContractMember member)
    {
        var parameters = string.Join(",", member.Parameters.Select(parameter =>
            (parameter.IsOut ? "out " : string.Empty) + Normalize(parameter.Type)));
        return $"{member.Name}({parameters})";
    }

    public static IReadOnlyList<ContractMember> Distinct(IEnumerable<ContractMember> members)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<ContractMember>();
        foreach (var member in members)
        {
            if (seen.Add(Key(member)))
                result.Add(member);
        }

        return result;
    }
}
