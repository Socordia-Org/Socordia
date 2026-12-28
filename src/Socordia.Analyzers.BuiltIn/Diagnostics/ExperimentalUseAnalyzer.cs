using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;
using Socordia.LSP.Core;

namespace Socordia.LSP.Analysis;

/// <summary>
/// SOC047: a use of a declaration marked <c>@Experimental</c>. The use is a warning, and the message of the attribute,
/// when given, is part of it. It needs the semantic model to find the uses across the project, so it is silent without one.
/// </summary>
public sealed class ExperimentalUseAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC047", "Use of an experimental declaration", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        if (context.Semantic is not { } semantic)
            return;

        // A module marked experimental makes every declaration in it experimental, with the module's message. A declaration
        // with its own attribute keeps that one, so it overrides the module default. The module default is not emitted.
        var moduleAttribute = context.Unit.Declarations.Children.OfType<ModuleDeclaration>()
            .SelectMany(module => module.Attributes)
            .FirstOrDefault(a => a.Is("Experimental"));

        foreach (var declaration in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<Declaration>())
        {
            // A local variable cannot carry an attribute, so the module default does not reach it.
            var own = declaration.Attributes.FirstOrDefault(a => a.Is("Experimental"));
            var attribute = own ?? (declaration is VariableStatement ? null : moduleAttribute);
            if (attribute is null || DeclarationNames.Of(declaration) is not { Length: > 0 } name)
                continue;

            var message = MessageOf(attribute);
            foreach (var use in semantic.FindUsages(name))
            {
                // A use inside another experimental declaration is not reported: the caller is experimental as well.
                if (use.Document == context.Unit.Document.Name && IsInsideExperimental(context.Unit, use.Span))
                    continue;

                var text = message is null
                    ? $"'{name}' is experimental."
                    : $"'{name}' is experimental: {message}";
                context.Report(Descriptor, text, use.Span, data: name, node: declaration);
            }
        }
    }

    /// <summary>The text of the first argument when it is a string literal, otherwise null.</summary>
    public static string? MessageOf(Socordia.CodeAnalysis.AST.Attribute attribute) =>
        attribute.Children.OfType<AstNode>().FirstOrDefault() is LiteralNode { Value: string text } ? text : null;

    /// <summary>The experimental attribute of a declaration, or null when it is not experimental.</summary>
    public static Socordia.CodeAnalysis.AST.Attribute? ExperimentalOf(Declaration declaration) =>
        declaration.Attributes.FirstOrDefault(a => a.Is("Experimental"));

    private static bool IsInsideExperimental(CompilationUnit unit, (int Start, int End) span) =>
        AstTraversal.DescendantsAndSelfDistinct(unit.Declarations).OfType<Declaration>()
            .Any(declaration => declaration.Attributes.Any(a => a.Is("Experimental"))
                && declaration.Span is { } outer && outer.Start <= span.Start && span.End <= outer.End);
}
