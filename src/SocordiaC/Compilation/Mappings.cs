using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.Declarations;

namespace SocordiaC.Compilation;

public static class Mappings
{
    public static readonly Dictionary<FunctionDefinition, MethodDef> Functions = [];

    // The reverse lookup of Functions, filled when a body is compiled, so a call can find the parameter and return
    // tags of the function that was called.
    public static readonly Dictionary<MethodDef, FunctionDefinition> FunctionNodes = [];
    public static readonly Dictionary<ClassDeclaration, TypeDef> Types = [];
    public static readonly Dictionary<EnumDeclaration, TypeDef> Enums = [];
    public static readonly Dictionary<DelegateDeclaration, TypeDef> Delegates = [];

    // The structs of this compilation that are declared with `@InterpolatedStringHandler`.
    public static readonly HashSet<TypeDef> InterpolatedStringHandlers = [];

    // The mappings belong to one compilation. A process such as a reused MSBuild node compiles several, and a function
    // left over from an earlier one would be compiled again.
    public static void Reset()
    {
        Functions.Clear();
        FunctionNodes.Clear();
        Types.Clear();
        Enums.Clear();
        Delegates.Clear();
        InterpolatedStringHandlers.Clear();
    }
}