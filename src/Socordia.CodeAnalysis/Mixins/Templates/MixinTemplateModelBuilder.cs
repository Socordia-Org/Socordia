using System.Text;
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
            [.. mixin.Attributes.Select(attribute => MixinSourceText.AttributeText(attribute, documentText))],
            [.. MembersOf(mixin, documentText, names, typeParameters)],
            [.. RulesOf(mixin)
                .Select(rule => new MixinRuleTemplate(rule.Side, rule.Types,
                    MixinFragmenter.Fragmentize(rule.Code, names, inRule: true, typeParameters),
                    RuleGraphOf(rule.Code, names, typeParameters)))],
            [.. mixin.TypeParameterDefaults.Select(defaultType => defaultType?.ToString())],
            [.. mixin.GenericConstraints.Select(ConstraintText)],
            [.. mixin.Includes.Select(reference => SourceOf(reference, documentText))],
            mixin.VariadicTypeParameter);
    }

    // The `$rule` blocks of a mixin in source order, including those written inside an `implement` block.
    // The `$rule` blocks of a mixin, found in source order; a rule is not part of the code of a member.
    private static IEnumerable<MixinRule> RulesOf(AstNode node)
    {
        foreach (var child in node.Children)
        {
            if (child is MixinRule rule)
                yield return rule;

            foreach (var nested in RulesOf(child))
                yield return nested;
        }
    }

    // `where T : class, IMarker`: one clause as written after the keyword.
    private static string ConstraintText(GenericConstraintClause clause) =>
        clause.Parameter + " : " + string.Join(", ", clause.Constraints.Select(constraint => constraint.ToString()));

    private static IEnumerable<MixinMemberTemplate> MembersOf(MixinDeclaration mixin, string documentText,
        IReadOnlyCollection<string> parameters, IReadOnlyCollection<string> typeParameters)
    {
        var description = DescriptionOf(mixin);
        var descriptionDirective = description is null ? null : DocDirective(description);
        var pendingDocs = new List<string>();

        foreach (var member in mixin.Members)
        {
            var source = SourceOf(member, documentText);

            if (member is EmptyNode)
            {
                if (IsDocDirective(source))
                {
                    pendingDocs.Add(source.Trim());
                    continue;
                }

                if (!IsRawLogic(source) || IsRuleDeclaration(source))
                    continue;
            }

            var docDirective = pendingDocs.Count > 0
                ? string.Join("\n    ", pendingDocs)
                : descriptionDirective;
            pendingDocs.Clear();

            if (docDirective is not null && member is ImplementationDeclaration implementation)
                source = InjectDoc(source, implementation, docDirective, documentText);

            // The variadic type parameter, the last one of a variadic mixin, is what `$types` loops over.
            var variadicName = mixin.VariadicTypeParameter ? typeParameters.Last() : null;
            var body = MixinFragmenter.Fragmentize(source, parameters,
                typeParameters: typeParameters, variadicName: variadicName);

            if (docDirective is not null && member is not ImplementationDeclaration)
            {
                var docFragments = MixinFragmenter.Fragmentize(docDirective, parameters,
                    typeParameters: typeParameters);
                body = ApplyDoc(body, docFragments, recurse: member is EmptyNode);
            }

            // A quote keeps the graph of its body, so the template carries the quote as syntax as well as text.
            body = [.. body.Select(fragment => fragment is TemplateQuoteBinding binding
                ? binding with { Graph = QuoteGraphOf(binding.Body, parameters, typeParameters) }
                : fragment)];

            yield return new MixinMemberTemplate(KindOf(member), body,
                GraphOf(member, body, parameters, typeParameters));
        }
    }

    // The text of the doc comment of a mixin, or null when it has none. Generated members without their own doc
    // comment take it as their description.
    private static string? DescriptionOf(MixinDeclaration mixin)
    {
        var inner = mixin.DocCommentOrDefault?.Document.DocumentElement?.InnerXml;
        return string.IsNullOrWhiteSpace(inner) ? null : inner.Trim();
    }

    // Adds the doc to each member the fragments generate: before a member directly, or inside the loop or type
    // condition when the member is written as one, so every generated member receives it. A member whose own doc
    // comes first keeps it.
    private static IReadOnlyList<TemplateFragment> ApplyDoc(IReadOnlyList<TemplateFragment> body,
        IReadOnlyList<TemplateFragment> doc, bool recurse)
    {
        if (HasLeadingDoc(body))
            return body;

        if (recurse && body.Any(fragment => fragment is TemplateMemberLoop or TemplateTypeCondition))
        {
            return [.. body.Select(fragment => fragment switch
            {
                TemplateMemberLoop loop => new TemplateMemberLoop(loop.Kind, loop.Separator,
                    ApplyDoc(loop.Body, doc, recurse: true)),
                TemplateTypeCondition condition => new TemplateTypeCondition(condition.Prefix,
                    ApplyDoc(condition.Body, doc, recurse: true)),
                _ => fragment
            })];
        }

        return [.. doc, new TemplateLiteral("\n    "), .. body];
    }

    private static bool HasLeadingDoc(IReadOnlyList<TemplateFragment> body)
    {
        foreach (var fragment in body)
        {
            if (fragment is not TemplateLiteral literal)
                return false;

            var trimmed = literal.Text.TrimStart();
            if (trimmed.Length == 0)
                continue;

            return trimmed.StartsWith("///", StringComparison.Ordinal);
        }

        return false;
    }

    // Adds the description as `$doc` to each inner member of an implementation block unless the member already has a
    // doc comment of its own.
    private static string InjectDoc(string source, ImplementationDeclaration implementation, string directive,
        string documentText)
    {
        if (implementation.Span is not { } blockSpan)
            return HasDoc(source) ? source : directive + "\n    " + source;

        var insertions = implementation.Members.OfType<Declaration>()
            .Where(inner => inner.DocCommentOrDefault is null
                            && inner.Span is { } span
                            && span.Start >= blockSpan.Start
                            && span.End <= blockSpan.End
                            && !HasDoc(documentText[span.Start..span.End]))
            .OrderByDescending(inner => inner.Span!.Value.Start)
            .ToList();

        if (insertions.Count == 0)
            return source;

        var text = source;

        foreach (var inner in insertions)
        {
            var offset = inner.Span!.Value.Start - blockSpan.Start;
            var indent = IndentationAt(source, offset);
            text = text.Insert(offset, directive + "\n" + indent);
        }

        return text;
    }

    private static bool HasDoc(string source)
    {
        var trimmed = source.TrimStart();
        return trimmed.StartsWith("///", StringComparison.Ordinal) || IsDocDirective(trimmed);
    }

    private static bool IsDocDirective(string text) =>
        text.TrimStart().StartsWith("$doc(", StringComparison.Ordinal);

    private static string IndentationAt(string source, int offset)
    {
        var lineStart = source.LastIndexOf('\n', Math.Max(0, offset - 1)) + 1;
        var indent = new StringBuilder();

        for (var index = lineStart; index < offset && char.IsWhiteSpace(source[index]) && source[index] != '\n'; index++)
            indent.Append(source[index]);

        return indent.ToString();
    }

    private static string DocDirective(string content)
    {
        var escaped = content
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r\n", "\\n")
            .Replace("\r", "\\n")
            .Replace("\n", "\\n")
            .Replace("\t", "\\t");
        return "$doc(\"" + escaped + "\")";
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

        // A doc comment is no syntax node, so the tree would lose it.
        if (ContainsDoc(body))
            return null;

        // A quote binding is compile-time syntax the parser does not read as a member; a splice is one the graph
        // resolves when the member is instantiated.
        if (ContainsQuoteBinding(body))
            return null;

        // A transform after a placeholder is applied by the text path only, so the tree would keep the raw name.
        if (ContainsTransformedArgument(body))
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

    // The graph of a quoted fragment that is a member, or null when it is written as text. The body is read as the
    // members of an implementation block, so a quote of a function, a field or a property has a graph; a body of
    // statements is read as the block of a function, so a quote that splices inside a loop has one too.
    private static TemplateSyntax? QuoteGraphOf(IReadOnlyList<TemplateFragment> body,
        IReadOnlyCollection<string> parameters, IReadOnlyCollection<string> typeParameters)
    {
        if (ContainsQuoteOrSplice(body))
            return null;

        var source = MixinTemplateRenderer.Render(body);

        if (MemberQuoteGraphOf(source, parameters, typeParameters) is { } member)
            return member;

        return BlockQuoteGraphOf(source, parameters, typeParameters);
    }

    // A quoted fragment of a member: the body is read as the single member of an implementation block.
    private static TemplateSyntax? MemberQuoteGraphOf(string source, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        var wrapped = "mixin Quote() { implement SELF { " + source + " } }";
        var unit = CompilationUnit.FromText("quote.scs", wrapped);

        if (unit.Messages.Count > 0
            || unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault() is not { } mixin
            || mixin.Members.OfType<ImplementationDeclaration>().ToList() is not [{ } implementation]
            || implementation.Members.Count() != 1)
            return null;

        return EncodeQuote(implementation.Members.Single(), parameters, typeParameters);
    }

    // A quoted fragment of statements: the body is read as the block of a function.
    private static TemplateSyntax? BlockQuoteGraphOf(string source, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        var wrapped = "mixin Quote() { implement SELF { func Body() { " + source + " } } }";
        var unit = CompilationUnit.FromText("quote.scs", wrapped);

        if (unit.Messages.Count > 0
            || unit.Declarations.Children.OfType<MixinDeclaration>().SingleOrDefault() is not { } mixin
            || mixin.Members.OfType<ImplementationDeclaration>().ToList() is not [{ } implementation]
            || implementation.Members.OfType<FunctionDefinition>().ToList() is not [{ Body: { } block }])
            return null;

        return EncodeQuote(block, parameters, typeParameters);
    }

    // A quoted fragment keeps the placeholders of a loop, because the splice decides which member of the loop it
    // stands for; the expansion of the loop checks the kind of placeholder against the loop.
    private static TemplateSyntax? EncodeQuote(AstNode node, IReadOnlyCollection<string> parameters,
        IReadOnlyCollection<string> typeParameters)
    {
        TemplateSyntax graph;

        try
        {
            graph = SyntaxEncoder.Encode(node, visitor => TemplateStrings.Replace(visitor, parameters, typeParameters));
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
               && TemplateGraph.CountRuleCodes(graph) == 0
               && TemplateGraph.IsUsable(graph, parameters, typeParameters, inLoop: true, inPropertyLoop: true)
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
            TemplateLiteral literal => IsTypeCondition(literal.Text),
            TemplateMemberLoop loop => HasTypeCondition(loop.Body),
            _ => false
        });

    private static bool ContainsDoc(IEnumerable<TemplateFragment> body) =>
        body.Any(fragment => fragment switch
        {
            TemplateLiteral literal => literal.Text.TrimStart().StartsWith("///", StringComparison.Ordinal),
            TemplateMemberLoop loop => ContainsDoc(loop.Body),
            TemplateTypeCondition condition => ContainsDoc(condition.Body),
            _ => false
        });

    private static bool ContainsQuoteBinding(IEnumerable<TemplateFragment> body) =>
        body.Any(fragment => fragment switch
        {
            TemplateQuoteBinding => true,
            TemplateMemberLoop loop => ContainsQuoteBinding(loop.Body),
            TemplateTypeCondition condition => ContainsQuoteBinding(condition.Body),
            _ => false
        });

    // A transform after a placeholder is written in the text of a loop too, which is only read when the loop renders, so
    // the text of every literal is checked for one.
    private static bool ContainsTransformedArgument(IEnumerable<TemplateFragment> body) =>
        body.Any(fragment => fragment switch
        {
            TemplateArgument argument => argument.Transforms.Length > 0,
            TemplateLiteral literal => TransformedPlaceholder.IsMatch(literal.Text),
            TemplateMemberLoop loop => ContainsTransformedArgument(loop.Body),
            TemplateTypeCondition condition => ContainsTransformedArgument(condition.Body),
            _ => false
        });

    private static readonly System.Text.RegularExpressions.Regex TransformedPlaceholder =
        new(@"\$[A-Za-z_]\w*\|");

    private static bool ContainsQuoteOrSplice(IEnumerable<TemplateFragment> body) =>
        body.Any(fragment => fragment switch
        {
            TemplateQuoteBinding or TemplateSplice => true,
            TemplateMemberLoop loop => ContainsQuoteOrSplice(loop.Body),
            TemplateTypeCondition condition => ContainsQuoteOrSplice(condition.Body),
            _ => false
        });

    // A `$rule` block is kept in the rules of the template and never becomes a member of the target.
    private static bool IsRuleDeclaration(string text) =>
        text.TrimStart().StartsWith("$rule(", StringComparison.Ordinal);

    private static bool IsRawLogic(string text) => text.TrimStart().StartsWith('$');

    // A `$if $type.StartsWith(...)` block is not read as a statement, so the tree of the member would lose it.
    private static bool IsTypeCondition(string text) =>
        text.TrimStart().StartsWith("$if $type", StringComparison.Ordinal);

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