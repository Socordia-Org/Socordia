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
            [.. mixin.Requirements.Select(requirement => requirement.ToString())
                .Concat(mixin.MemberRequirements.Select(requirement => requirement.Text))],
            [.. mixin.Implementations.Select(implementation => implementation.ToString())],
            [.. mixin.Annotations.Select(MixinSourceText.AnnotationText)],
            [.. MembersOf(mixin, documentText, names, typeParameters)],
            [.. MixinSourceText.RulesOf(SourceOf(mixin, documentText))
                .Select(rule => new MixinRuleTemplate(rule.Side, rule.Types,
                    MixinFragmenter.Fragmentize(rule.Code, names, inRule: true, typeParameters),
                    RuleGraphOf(rule.Code, names, typeParameters)))],
            [.. mixin.TypeParameterDefaults.Select(defaultType => defaultType?.ToString())],
            [.. mixin.GenericConstraints.Select(ConstraintText)],
            MixinSourceText.DeclarationSource(mixin, documentText));
    }

    // `where T : class, IMarker`: one clause as written after the keyword.
    private static string ConstraintText(GenericConstraintClause clause) =>
        clause.Parameter + " : " + string.Join(", ", clause.Constraints.Select(constraint => constraint.ToString()));

    private static IEnumerable<MixinMemberTemplate> MembersOf(MixinDeclaration mixin, string documentText,
        IReadOnlyCollection<string> parameters, IReadOnlyCollection<string> typeParameters)
    {
        foreach (var member in mixin.Members)
        {
            var source = SourceOf(member, documentText);

            if (member is EmptyNode && (!IsRawLogic(source) || IsRuleDeclaration(source)))
                continue;

            var body = MixinFragmenter.Fragmentize(source, parameters,
                typeParameters: typeParameters);

            yield return new MixinMemberTemplate(KindOf(member), body,
                GraphOf(member, body, parameters, typeParameters));
        }
    }

    // The member's syntax tree as a graph, or null when the expansion has to render it as text. The parser skips a
    // `$fields` block it cannot read as statements and the expression form of `$fields`; a placeholder inside a string
    // is plain text in the syntax tree.
    private static TemplateSyntax? GraphOf(AstNode member, IReadOnlyList<TemplateFragment> body,
        IReadOnlyCollection<string> parameters, IReadOnlyCollection<string> typeParameters)
    {
        // A tree does not keep a parenthesis, so a body that starts with one would be joined in another order.
        if (StartsWithParenthesis(body))
            return null;

        // The parser skips a type condition like a loop it cannot read, so the tree would lose its block.
        if (HasTypeCondition(body))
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
        if (CountLoops(body) != TemplateGraph.CountLoops(graph)
            || CountRuleCodes(body) != TemplateGraph.CountRuleCodes(graph))
            return null;

        return TemplateGraph.IsUsable(graph, parameters, typeParameters) ? graph : null;
    }

    // The graph of the code of a rule, or null when the rule is written as text. A rule is a list of statements, which
    // is a `Block`, or one expression, which is the node itself. It can hold `$value` and `$code` but no loop.
    private static TemplateSyntax? RuleGraphOf(string code, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        var trimmed = code.Trim();

        if (trimmed.Length == 0)
            return null;

        var isStatements = trimmed[^1] is ';' or '}';
        var wrapped = "mixin Rule() { implement SELF { func Body() { "
                      + (isStatements ? trimmed : "return " + trimmed + ";") + " } } }";
        var unit = CompilationUnit.FromText("rule.scs", wrapped);

        if (unit.Messages.Count > 0
            || unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault() is not { } mixin
            || mixin.Members.OfType<ImplementationDeclaration>().SingleOrDefault() is not { } implementation
            || implementation.Members.OfType<FunctionDefinition>().SingleOrDefault() is not { Body: { } block })
            return null;

        TemplateSyntax graph;

        try
        {
            graph = SyntaxEncoder.Encode(isStatements ? block : block.Children.OfType<ReturnStatement>().Single()
                .Children[0], node => TemplateStrings.Replace(node, parameters, typeParameters));
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        return TemplateGraph.CountLoops(graph) == 0
               && TemplateGraph.IsUsable(graph, parameters, typeParameters, inLoop: true, inRule: true)
            ? graph
            : null;
    }

    // True when a loop of the text starts its body with a parenthesis.
    private static bool StartsWithParenthesis(IEnumerable<TemplateFragment> body) =>
        body.Any(fragment => fragment switch
        {
            TemplateMemberLoop loop => LoopBodyStartsWithParenthesis(loop.Separator, loop.Body),
            _ => false
        });

    private static bool LoopBodyStartsWithParenthesis(string separator, IReadOnlyList<TemplateFragment> body) =>
        separator.Length > 0 && body.FirstOrDefault() is TemplateLiteral literal
                             && literal.Text.TrimStart().StartsWith('(')
        || StartsWithParenthesis(body);

    private static bool HasTypeCondition(IEnumerable<TemplateFragment> body) =>
        body.Any(fragment => fragment switch
        {
            TemplateTypeCondition => true,
            TemplateLiteral literal => IsRawLogic(literal.Text),
            TemplateMemberLoop loop => HasTypeCondition(loop.Body),
            _ => false
        });

    // A `$rule` block is kept in the rules of the template and never becomes a member of the target.
    private static bool IsRuleDeclaration(string text) =>
        text.TrimStart().StartsWith("$rule(", StringComparison.Ordinal);

    private static bool IsRawLogic(string text)
    {
        var trimmed = text.TrimStart();

        if (!trimmed.StartsWith('$'))
            return false;

        // Every compile-time marker is kept out of the syntax graph: the graph cannot represent raw logic, so the
        // member has to take the text path where the expander evaluates it.
        return trimmed.StartsWith('$');
    }

    private static int CountLoops(IEnumerable<TemplateFragment> body) =>
        body.Sum(fragment => fragment switch
        {
            TemplateMemberLoop loop => 1 + CountLoops(loop.Body),
            TemplateTypeCondition condition => CountLoops(condition.Body),
            _ => 0
        });

    private static int CountRuleCodes(IEnumerable<TemplateFragment> body) =>
        body.Sum(fragment => fragment switch
        {
            TemplateRuleCode => 1,
            TemplateMemberLoop loop => CountRuleCodes(loop.Body),
            TemplateTypeCondition condition => CountRuleCodes(condition.Body),
            _ => 0
        });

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