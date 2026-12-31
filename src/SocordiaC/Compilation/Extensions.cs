using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST;
using SocordiaC.Compilation;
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
                    compilation.Resolver.Import(typeof(Socordia.Core.CompilerService.UnionAttribute))
                        .FindMethod(".ctor")
                )
            );
    }

    public static void AddStringEnumAttribute(this TypeDef type, Cilica.Compilation compilation)
    {
        type.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(Socordia.Core.CompilerService.StringEnumAttribute))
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

    // Marks a static class or one of its methods as holding extension methods, as C# does. The runtime's own marker is
    // used, so a C# caller sees the method as an extension too.
    public static void AddExtensionAttribute(this ModuleEntity entity, Cilica.Compilation compilation)
    {
        entity.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(ExtensionAttribute))
                        .FindMethod(".ctor")
                )
            );
    }

    // Marks a method as a module initializer. The runtime only calls the module's own initializer, so the mark is for
    // readers of the assembly; the call itself is emitted into `<Module>..cctor`.
    public static void AddModuleInitializerAttribute(this ModuleEntity entity, Cilica.Compilation compilation)
    {
        entity.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(ModuleInitializerAttribute))
                        .FindMethod(".ctor")
                )
            );
    }

    // Marks a struct type or an instance member as non-mutating receiver, as C# does for `readonly struct` and
    // `readonly` members. The runtime's own marker is used, so a C# caller sees the same immutability.
    public static void AddIsReadOnlyAttribute(this ModuleEntity entity, Cilica.Compilation compilation)
    {
        entity.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(IsReadOnlyAttribute))
                        .FindMethod(".ctor")
                )
            );
    }

    public static bool HasIsReadOnlyAttribute(this ModuleEntity entity) =>
        entity.GetCustomAttribs(false).Any(attribute => attribute.Type.Name == nameof(IsReadOnlyAttribute));

    // Marks a parameter as collecting the extra arguments of a call. The attribute is the runtime's own marker, so a
    // call from another compilation finds the parameter too.
    public static void AddParamArrayAttribute(this ParamDef parameter, Cilica.Compilation compilation)
    {
        parameter.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(ParamArrayAttribute))
                        .FindMethod(".ctor")
                )
            );
    }

    // Marks a parameter whose argument must be a compile-time constant. The attribute is the runtime's own marker, as in C#.
    public static void AddConstantExpectedAttribute(this ParamDef parameter, Cilica.Compilation compilation)
    {
        parameter.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(System.Diagnostics.CodeAnalysis.ConstantExpectedAttribute))
                        .FindMethod(".ctor")
                )
            );
    }

    // The syntax names `@StringSyntax` accepts: the values of the C# `StringSyntaxAttribute`.
    public static readonly HashSet<string> KnownStringSyntaxes =
    [
        "C#", "F#", "Visual Basic", "CompositeFormat", "DateOnlyFormat", "DateTimeFormat", "EnumFormat", "GuidFormat",
        "Json", "NumericFormat", "Regex", "TimeOnlyFormat", "TimeSpanFormat", "Uri", "Xml"
    ];

    // Marks a string parameter with the syntax it holds. The attribute is the C# one, so a C# caller reads the same mark.
    public static void AddStringSyntaxAttribute(this ParamDef parameter, string syntax, Cilica.Compilation compilation)
    {
        var ctor = compilation.Resolver.Import(typeof(System.Diagnostics.CodeAnalysis.StringSyntaxAttribute))
            .FindMethod(".ctor")!;
        parameter.GetCustomAttribs(false).Add(new CustomAttrib(ctor, [syntax]));
    }

    // A parameter of a named tuple type carries the element names in TupleElementNamesAttribute, so a caller in another
    // assembly checks a named tuple literal against them.
    public static void AddTupleElementNamesAttribute(this ParamDef parameter, IReadOnlyList<string?> names,
        Cilica.Compilation compilation)
    {
        var ctor = compilation.Resolver.Import(typeof(System.Runtime.CompilerServices.TupleElementNamesAttribute))
            .FindMethod(".ctor");
        parameter.GetCustomAttribs(false)
            .Add(new CustomAttrib(ctor, [names.Select(name => name ?? "").ToArray()]));
    }

    // Marks a string parameter whose omitted value is the written name of the argument named by `argumentName`. C# does
    // not fill it, so the marker is Socordia metadata: a Socordia caller in another assembly reads it back from here.
    public static void AddCallerArgumentNameAttribute(this ParamDef parameter, string argumentName,
        KnownAttributes known)
    {
        parameter.GetCustomAttribs(false).Add(known.GetAttribute<Socordia.Core.CompilerService.CallerArgumentNameAttribute>(argumentName));
    }

    // Marks a string parameter whose omitted value is the source text of the argument named by `argumentName`. The
    // attribute is the runtime's own marker, so a C# caller and a Socordia caller of the same method see the same one.
    public static void AddCallerArgumentExpressionAttribute(this ParamDef parameter, string argumentName,
        Cilica.Compilation compilation)
    {
        parameter.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(CallerArgumentExpressionAttribute))
                        .FindMethod(".ctor"),
                    [argumentName]
                )
            );
    }

    // Marks the token parameter an async iterator takes its cancellation token from when it is enumerated.
    public static void AddEnumeratorCancellationAttribute(this ParamDef parameter, Cilica.Compilation compilation)
    {
        parameter.GetCustomAttribs(false)
            .Add(new CustomAttrib(
                    compilation.Resolver.Import(typeof(System.Runtime.CompilerServices.EnumeratorCancellationAttribute))
                        .FindMethod(".ctor")
                )
            );
    }
}