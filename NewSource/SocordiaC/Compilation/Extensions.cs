using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using System.Runtime.CompilerServices;

namespace Socordia.Compilation;

public static class Extensions
{
    public static void EnsureType<T>(this Value value, AstNode node)
    {
        // Socordia names bool "bool", but typeof(bool).FullName is "System.Boolean".
        var actual = value.ResultType.ToString();
        var matches = actual == typeof(T).FullName || (typeof(T) == typeof(bool) && actual == "bool");
        if (!matches)
        {
            node.AddError($"Expected value of type {typeof(T)}, but got {value.ResultType}");
        }
    }

    public static void AddUnionAttribute(this ModuleEntity entity, Cilica.Compilation compilation)
    {
        entity.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(System.Runtime.CompilerServices.UnionAttribute))
                        .FindMethod(".ctor")
                )
            );
    }

    public static void AddCompilerGeneratedAttribute(this ModuleEntity entity, Cilica.Compilation compilation)
    {
        entity.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(CompilerGeneratedAttribute))
                        .FindMethod(".ctor")
                )
            );
    }
}