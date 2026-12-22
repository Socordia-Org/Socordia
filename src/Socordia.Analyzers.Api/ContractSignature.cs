using Socordia.CodeAnalysis.AST;

namespace Socordia.LSP.Analysis;

// Helpers shared by the contract resolvers and the analyzer that compares a type with its contract.
public static class ContractSignature
{
    public static string Normalize(string type)
    {
        var compact = new string(type.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return ClrTypeNames.TryGetSocordiaName(compact, out var alias) ? alias : compact;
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
