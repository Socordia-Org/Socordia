using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

public sealed record ImplementMember(
    string Name,
    IReadOnlyList<ContractParameter> Parameters,
    string ReturnType,
    bool RequiresOverride,
    string Access = "public");
