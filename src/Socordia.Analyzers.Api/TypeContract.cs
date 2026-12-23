using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// A type contract as an analyzer sees it: the interface methods, or the overridable members of a base class, including
// the members inherited from its base types. For an enum or union, Cases holds the member or variant names.
public sealed record TypeContract(string Name, ContractKind Kind, IReadOnlyList<ContractMember> Members,
    IReadOnlyList<string>? Cases = null);
