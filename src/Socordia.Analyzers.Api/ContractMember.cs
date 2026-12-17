using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

public sealed record ContractMember(
    string Name,
    IReadOnlyList<ContractParameter> Parameters,
    string ReturnType,
    bool IsAbstract = false,
    bool IsVirtual = false,
    bool IsStatic = false,
    string Access = "public");
