using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Mixins;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.LSP.Analysis;

// SOC042: a `$rule` whose side no `$code` placeholder in the same mixin asks for can never be selected, because the
// expander only chooses rules by the side a `$code(side, …)` names. The check reads the source, since it skips rules.
public sealed class UnusedMixinRuleAnalyzer : IDiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Descriptor =
        new("SOC042", "Unused mixin rule", MessageSeverity.Warning, "Usage");

    public IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Descriptor];

    public void Analyze(AnalysisContext context)
    {
        var text = context.Unit.Document.Text;

        foreach (var mixin in AstTraversal.DescendantsAndSelfDistinct(context.Unit.Declarations).OfType<MixinDeclaration>())
        {
            if (mixin.Span is not { } span || span.Start < 0 || span.End > text.Length)
                continue;

            var source = text[span.Start..span.End];
            var rules = MixinSourceText.RulesOf(source);

            if (rules.Count == 0)
                continue;

            var sides = MixinSourceText.CodeSidesOf(source);

            foreach (var rule in rules.Where(rule => !sides.Contains(rule.Side)))
            {
                context.Report(Descriptor,
                    $"Rule for side '{rule.Side}' is never used: no $code in mixin '{mixin.Name}' asks for "
                    + $"'{rule.Side}'.",
                    (span.Start + rule.Start, span.Start + rule.End), data: rule.Side);
            }
        }
    }
}
