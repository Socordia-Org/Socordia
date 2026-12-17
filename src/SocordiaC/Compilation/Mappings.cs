using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.Declarations;

namespace SocordiaC.Compilation;

public static class Mappings
{
    public static readonly Dictionary<FunctionDefinition, MethodDef> Functions = [];
    public static readonly Dictionary<ClassDeclaration, TypeDef> Types = [];
    public static readonly Dictionary<DelegateDeclaration, TypeDef> Delegates = [];

    // The structs of this compilation that are declared with `@InterpolatedStringHandler`.
    public static readonly HashSet<TypeDef> InterpolatedStringHandlers = [];
}