using System.Text.RegularExpressions;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// SOC019: a declared name does not follow the naming rule of its kind. The rule is set per kind in the .editorconfig:
// `socordia_naming.<kind>.prefix` is the text the name starts with, and `socordia_naming.<kind>.casing` is the casing of
// the rest (pascal, camel, snake, upper_snake). A setting that is missing or empty is not checked.
public sealed class NamingPrefixAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC019", "Name does not follow the naming rule", MessageSeverity.Info, "Naming", ConfiguredSeverity.Suggestion);

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        foreach (var declaration in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations))
        {
            if (NameAndKind(declaration) is not { } named || named.Span is null)
                continue;

            var prefix = Setting(context, named.Kind, "prefix");
            var suffix = Setting(context, named.Kind, "suffix");
            var casing = Setting(context, named.Kind, "casing");

            // The corrected name is the data of the finding, so the code fix renames to exactly this name.
            if (NamingRules.Correct(named.Name, prefix, suffix, casing) is not { } corrected)
                continue;

            context.Report(Descriptor,
                $"The {named.Kind} '{named.Name}' should be '{corrected}'.",
                NameSpan(context.Unit.Document.Text, named.Span.Value, named.Name), data: corrected, node: declaration);
        }
    }

    private static string Setting(AnalysisContext context, string kind, string key) =>
        context.Options.TryGetValue($"socordia_naming.{kind}.{key}", out var value) ? value.Trim() : string.Empty;

    // The declared name and its kind, as the editorconfig names the kind. Interface and struct come before class, since
    // both derive from it.
    private static NamedDeclaration? NameAndKind(AstNode node) => node switch
    {
        InterfaceDeclaration i => new("interface", i.Name, i.Span),
        StructDeclaration s => new("struct", s.Name, s.Span),
        ClassDeclaration c => new("class", c.Name, c.Span),
        UnionDeclaration u => new("union", u.Name, u.Span),
        EnumDeclaration e => new("enum", e.Name, e.Span),
        FunctionDefinition f => new("function", f.Signature.Name.Name, f.Span),
        PropertyDeclaration p => new("property", p.Name, p.Span),
        VariableStatement v => new(IsField(v) ? "field" : "variable", v.Name, v.Span),
        _ => null
    };

    // A variable statement inside a type is a field; one inside a function body is a local variable.
    private static bool IsField(VariableStatement variable) =>
        variable.Parent is not Block && variable.Parent?.Parent is not FunctionDefinition;

    // The span of the name itself. A declaration's span covers the whole declaration, so the name is searched for inside
    // it; the first whole-word match is the declared name, since it comes before the body.
    private static (int Start, int End) NameSpan(string text, (int Start, int End) declaration, string name)
    {
        var match = Regex.Match(text[declaration.Start..declaration.End], $@"\b{Regex.Escape(name)}\b");
        return match.Success
            ? (declaration.Start + match.Index, declaration.Start + match.Index + match.Length)
            : declaration;
    }

    private sealed record NamedDeclaration(string Kind, string Name, (int Start, int End)? Span);
}