using Socordia.CodeAnalysis.AST;
using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.Declarations;

namespace SocordiaC.Compilation;

public static class Mappings
{
    public static readonly Dictionary<FunctionDefinition, MethodDef> Functions = [];

    // The fields and event accessors declared `private`, recorded when they are created.
    public static readonly HashSet<object> PrivateMembers = new(ReferenceEqualityComparer.Instance);

    // The first `value[i]` of a method that calls an indexer accessor, so an error can point at it.
    public static readonly Dictionary<(MethodDef Origin, MethodDef Accessor), AstNode> IndexerUses = [];

    // The members an expression tree names. It finds them by reflection, so no instruction refers to them.
    public static readonly List<(MethodDef Origin, MemberDesc Member, AstNode At, bool IsIndexer)> ReflectedUses = [];

    // The method that a lambda or the type of an iterator was generated from, by the generated method or type.
    public static readonly Dictionary<object, MethodDef> SynthesizedOrigins = new(ReferenceEqualityComparer.Instance);

    // The reverse lookup of Functions, filled when a body is compiled, so a call can find the parameter and return
    // tags of the function that was called.
    public static readonly Dictionary<MethodDef, FunctionDefinition> FunctionNodes = [];
    // The extra methods of a function that an `implement ... with` block compiles once per type of its list. Functions
    // keeps the single method of every other function, so a node stays mapped to one method there.
    public static readonly Dictionary<FunctionDefinition, List<MethodDef>> FunctionCopies = [];

    // The element names of a field declared with a named tuple type, by the field. Filled when the field is created.
    public static readonly Dictionary<FieldDesc, List<string?>> FieldElementNames = [];

    // The type that `SELF` stands for in a copy, by its method.
    public static readonly Dictionary<MethodDef, TypeDesc> SelfTypes = [];

    // The type `SELF` stands for while a copy is emitted or its body is compiled, or null outside a copy.
    public static TypeDesc? CurrentSelf;

    // The splice plans an `il` block recorded while its method body was compiled, by method. Consumed and removed
    // when the method's IL body is assembled in `CompileFunctionsStage`.
    public static readonly Dictionary<MethodDef, List<SocordiaC.Compilation.Listeners.Body.IlSplicePlan>> PendingIl = [];

    // Every function with the method compiled from it, including the copies of `implement ... with`.
    // A snapshot, so a caller can compile bodies while it goes through the list: compiling a body may register more
    // functions, which would otherwise change the dictionaries during the enumeration.
    public static List<(FunctionDefinition Node, MethodDef Method)> AllFunctions()
    {
        var all = new List<(FunctionDefinition Node, MethodDef Method)>();

        foreach (var (node, method) in Functions)
        {
            all.Add((node, method));
        }

        foreach (var (node, methods) in FunctionCopies)
        {
            foreach (var method in methods)
            {
                all.Add((node, method));
            }
        }

        return all;
    }

    public static readonly Dictionary<ClassDeclaration, TypeDef> Types = [];
    public static readonly Dictionary<EnumDeclaration, TypeDef> Enums = [];
    public static readonly Dictionary<DelegateDeclaration, TypeDef> Delegates = [];

    // The structs of this compilation that are declared with `@InterpolatedStringHandler`.
    public static readonly HashSet<TypeDef> InterpolatedStringHandlers = [];

    // The `bitfield` types of this compilation: their values combine with `&`, `|` and `^`, unlike a plain enum.
    public static readonly HashSet<TypeDef> BitFields = [];

    // The mappings belong to one compilation. A process such as a reused MSBuild node compiles several, and a function
    // left over from an earlier one would be compiled again.
    // The method the source code of this body is written in.
    public static MethodDef OriginOf(MethodDef method)
    {
        while (SynthesizedOrigins.TryGetValue(method, out var origin)
               || SynthesizedOrigins.TryGetValue(method.DeclaringType, out origin))
        {
            method = origin;
        }

        return method;
    }

    public static void Reset()
    {
        Functions.Clear();
        FunctionNodes.Clear();
        FunctionCopies.Clear();
        SelfTypes.Clear();
        FieldElementNames.Clear();
        CurrentSelf = null;
        Types.Clear();
        SynthesizedOrigins.Clear();
        PrivateMembers.Clear();
        PendingIl.Clear();
        IndexerUses.Clear();
        ReflectedUses.Clear();
        Enums.Clear();
        Delegates.Clear();
        InterpolatedStringHandlers.Clear();
    }
}