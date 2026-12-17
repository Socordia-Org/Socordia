using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public enum GenericConstraintKind
{
    Class,
    Struct,
    New,
    Unmanaged,
    NotNull,
    Default,
    Type
}
