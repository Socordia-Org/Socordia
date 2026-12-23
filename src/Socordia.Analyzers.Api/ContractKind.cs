using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// The kind of a type whose members an analyzer needs.
public enum ContractKind
{
    Class,
    Struct,
    Interface,
    Other,
    Enum,
    Union
}
