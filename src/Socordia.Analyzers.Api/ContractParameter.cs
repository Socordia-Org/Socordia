using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

public sealed record ContractParameter(string Name, string Type, bool IsOut = false, bool IsParams = false);
