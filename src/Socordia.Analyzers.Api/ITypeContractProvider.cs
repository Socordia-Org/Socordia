using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// Supplies the contracts of types from other documents and referenced assemblies, so an analyzer can compare a type with
// the interface or base class it names.
public interface ITypeContractProvider
{
    TypeContract? Resolve(TypeName typeName, CompilationUnit context);
}
