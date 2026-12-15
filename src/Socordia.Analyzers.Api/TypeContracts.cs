using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// The kind of a type whose members an analyzer needs.
public enum ContractKind
{
    Class,
    Struct,
    Interface,
    Other
}

public sealed record ContractParameter(string Name, string Type, bool IsOut = false, bool IsParams = false);

public sealed record ContractMember(
    string Name,
    IReadOnlyList<ContractParameter> Parameters,
    string ReturnType,
    bool IsAbstract = false,
    bool IsVirtual = false,
    bool IsStatic = false,
    string Access = "public");

// A type contract as an analyzer sees it: the interface methods, or the overridable members of a base class, including
// the members inherited from its base types.
public sealed record TypeContract(string Name, ContractKind Kind, IReadOnlyList<ContractMember> Members);

// Supplies the contracts of types from other documents and referenced assemblies, so an analyzer can compare a type with
// the interface or base class it names.
public interface ITypeContractProvider
{
    TypeContract? Resolve(TypeName typeName, CompilationUnit context);
}

public sealed record ImplementMember(
    string Name,
    IReadOnlyList<ContractParameter> Parameters,
    string ReturnType,
    bool RequiresOverride,
    string Access = "public");

public sealed record ImplementMembersPayload(
    string TargetType,
    string ContractName,
    bool IsInterface,
    IReadOnlyList<ImplementMember> Members);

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
