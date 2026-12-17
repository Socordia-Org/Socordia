using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

public sealed record ImplementMembersPayload(
    string TargetType,
    string ContractName,
    bool IsInterface,
    IReadOnlyList<ImplementMember> Members);
