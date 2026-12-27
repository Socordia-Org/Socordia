using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.Macros;

// What the expander needs to know about a declared macro. Computed once when the macro is collected, so a call
// does not search the declaration again.
public sealed class MacroInfo
{
    private MacroInfo(MacroDeclaration declaration)
    {
        Declaration = declaration;
        ValueParameters = declaration.Signature.Parameters.Where(p => !IsBlockParameter(p)).ToList();
        BlockParameter = declaration.Signature.Parameters.FirstOrDefault(IsBlockParameter)?.Name;
        Quote = declaration.Body.Children.OfType<QuasiQuote>().FirstOrDefault();
        IsTyped = Attributes(declaration, "Typed").Any();
        BuiltIns = Attributes(declaration, "BuiltIn")
            .SelectMany(a => a.Children.OfType<LiteralNode>())
            .Select(l => l.Value as string)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
    }

    public MacroDeclaration Declaration { get; }

    // The parameters filled by arguments in parentheses, in order.
    public IReadOnlyList<ParameterDeclaration> ValueParameters { get; }

    // The name of the parameter declared with type `block`, which takes the call's trailing `{ ... }`, or null.
    public string? BlockParameter { get; }

    // The quotation the macro expands to. A typed macro may instead choose a quotation at compile time.
    public QuasiQuote? Quote { get; }

    // `@Typed`: expanded in the body compilation, once the argument types are known.
    public bool IsTyped { get; }

    // The compiler behaviours requested with `@BuiltIn("…")`. One attribute names them all, so a new behaviour needs
    // no new attribute type.
    public IReadOnlySet<string> BuiltIns { get; }

    // `@BuiltIn("debug_only")`: the expansion is dropped outside a debug build.
    public bool IsDebugOnly => BuiltIns.Contains(DebugOnly);

    // `@BuiltIn("defer")`: the expansion runs when the enclosing block is left.
    public bool IsDeferred => BuiltIns.Contains(Defer);

    public const string DebugOnly = "debug_only";
    public const string Defer = "defer";

    // The behaviours the compiler knows. Any other name is reported, so a typo is not silently ignored.
    public static readonly IReadOnlySet<string> KnownBuiltIns = new HashSet<string> { DebugOnly, Defer };

    public static MacroInfo For(MacroDeclaration declaration)
    {
        return new MacroInfo(declaration);
    }

    public static bool IsBlockParameter(ParameterDeclaration parameter)
    {
        return parameter.Type is SimpleTypeName { Name: "block" or "lambda" };
    }

    // A parameter declared `lambda` takes the trailing block as the body of a zero-argument lambda.
    public static bool IsLambdaParameter(ParameterDeclaration parameter)
    {
        return parameter.Type is SimpleTypeName { Name: "lambda" };
    }

    // An attribute is written by its short name (`@Typed`), with the `Attribute` suffix, or by its full name in the
    // runtime's CompilerService namespace.
    private static IEnumerable<Attribute> Attributes(MacroDeclaration declaration, string name)
    {
        return declaration.Attributes.Where(a =>
            (a.Name is SimpleTypeName simple && (simple.Name == name || simple.Name == name + "Attribute"))
            || a.Name.ToString() == $"Socordia.Core.CompilerService.{name}Attribute");
    }
}
