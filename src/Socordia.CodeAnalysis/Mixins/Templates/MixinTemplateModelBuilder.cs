using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;

namespace Socordia.CodeAnalysis.Mixins.Templates;

// Reads the declaration of a mixin as the model the expansion applies. A mixin of the compilation and one of a
// referenced library are applied the same way, so the code of a member is read once instead of once per target.
public static class MixinTemplateModelBuilder
{
    public static MixinTemplateModel FromDeclaration(MixinDeclaration mixin, string documentText)
    {
        var parameters = mixin.Parameters.ToList();
        var names = parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
        var typeParameters = mixin.TypeParameters;

        return new MixinTemplateModel(
            mixin.Name,
            typeParameters,
            mixin.TargetKinds,
            [.. parameters.Select(parameter => new MixinParameterTemplate(parameter.Name, parameter.Type.ToString(),
                DefaultOf(parameter, documentText, names, typeParameters)))],
            [.. mixin.Requirements.Select(requirement => requirement.ToString())],
            [.. mixin.Implementations.Select(implementation => implementation.ToString())],
            [.. mixin.Annotations.Select(MixinSourceText.AnnotationText)],
            [.. MembersOf(mixin, documentText, names, typeParameters)],
            [.. MixinSourceText.RulesOf(SourceOf(mixin, documentText))
                .Select(rule => new MixinRuleTemplate(rule.Side, rule.Types,
                    MixinFragmenter.Fragmentize(rule.Code, names, inRule: true, typeParameters)))],
            [.. mixin.TypeParameterDefaults.Select(defaultType => defaultType?.ToString())]);
    }

    private static IEnumerable<MixinMemberTemplate> MembersOf(MixinDeclaration mixin, string documentText,
        IReadOnlyCollection<string> parameters, IReadOnlyCollection<string> typeParameters)
    {
        foreach (var member in mixin.Members)
        {
            if (member is EmptyNode)
                continue;

            var body = MixinFragmenter.Fragmentize(SourceOf(member, documentText), parameters,
                typeParameters: typeParameters);

            yield return new MixinMemberTemplate(KindOf(member), body,
                GraphOf(member, body, parameters, typeParameters));
        }
    }

    // The member's syntax tree as a graph, or null when the expansion has to render it as text. The parser skips the
    // arguments of a `$code` placeholder, a `$fields` block it cannot read as statements and the expression form of
    // `$fields`; a placeholder inside a string is plain text in the syntax tree.
    private static TemplateSyntax? GraphOf(AstNode member, IReadOnlyList<TemplateFragment> body,
        IReadOnlyCollection<string> parameters, IReadOnlyCollection<string> typeParameters)
    {
        if (ContainsRuleCode(body))
            return null;

        TemplateSyntax graph;

        try
        {
            graph = SyntaxEncoder.Encode(member, node => TemplateStrings.Replace(node, parameters, typeParameters));
        }
        catch (NotSupportedException)
        {
            return null;
        }

        // A loop the parser could not read stays an empty node in the tree, so the loops of the text and of the tree
        // have to match, or the graph would silently lose one.
        if (CountLoops(body) != TemplateGraph.CountLoops(graph))
            return null;

        return TemplateGraph.IsUsable(graph, parameters, typeParameters) ? graph : null;
    }

    private static bool ContainsRuleCode(IEnumerable<TemplateFragment> body) =>
        body.Any(fragment => fragment is TemplateRuleCode
                             || fragment is TemplateFieldLoop loop && ContainsRuleCode(loop.Body));

    private static int CountLoops(IEnumerable<TemplateFragment> body) =>
        body.Sum(fragment => fragment is TemplateFieldLoop loop ? 1 + CountLoops(loop.Body) : 0);

    // A default is written in the mixin's own document, so its text stands where the parameter is declared.
    private static IReadOnlyList<TemplateFragment> DefaultOf(ParameterDeclaration parameter, string documentText,
        IReadOnlyCollection<string> parameters, IReadOnlyCollection<string> typeParameters) =>
        parameter.DefaultValue is { } value
            ? MixinFragmenter.Fragmentize(SourceOf(value, documentText), parameters, typeParameters: typeParameters)
            : [];

    private static string KindOf(AstNode member) => member switch
    {
        VariableStatement => nameof(MixinMemberKindName.Field),
        PropertyDeclaration => nameof(MixinMemberKindName.Property),
        FunctionDefinition => nameof(MixinMemberKindName.Function),
        IndexerDeclaration => nameof(MixinMemberKindName.Indexer),
        ImplementationDeclaration => nameof(MixinMemberKindName.Implementation),
        _ => nameof(MixinMemberKindName.Other)
    };

    private static string SourceOf(AstNode node, string documentText) =>
        node.Span is { } span && span.Start >= 0 && span.End <= documentText.Length
            ? documentText[span.Start..span.End]
            : string.Empty;
}