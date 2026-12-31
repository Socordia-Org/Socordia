using Socordia.CodeAnalysis.Mixins.Templates.Syntax;

namespace Socordia.CodeAnalysis.Mixins.Templates;

// A rule a mixin declares for one side and a set of declared types. Graph is the code of the rule as syntax nodes: a
// `Block` when the rule is a list of statements, or the expression itself, with `$value` still in it. It is null when
// the rule has to be written as text.
public sealed record MixinRuleTemplate(
    string Side,
    IReadOnlyList<string> Types,
    IReadOnlyList<TemplateFragment> Code,
    TemplateSyntax? Graph = null)
{
    // The rule that fits a declared type, with a fallback order of exact type, interface constraint, target kind,
    // array and wildcard. `ambigous` is true when two rules fit equally well, so the caller can report it.
    public static MixinRuleTemplate? Select(IReadOnlyList<MixinRuleTemplate> rules, string side, string type,
        string? targetKind, IReadOnlyCollection<string>? interfaces, out bool ambiguous,
        IReadOnlyCollection<string>? mixins = null)
    {
        var best = (Rule: (MixinRuleTemplate?)null, Score: -1, Ambigous: false);

        foreach (var rule in rules.Where(rule => rule.Side == side))
        {
            var score = rule.Types
                .Select(candidate => Score(candidate, type, targetKind, interfaces, mixins))
                .DefaultIfEmpty(-1).Max();

            if (score < 0)
                continue;

            if (score > best.Score)
                best = (rule, score, false);
            else if (score == best.Score && !ReferenceEquals(best.Rule, rule))
                best.Ambigous = true;
        }

        ambiguous = best.Ambigous;
        return best.Rule;
    }

    public static MixinRuleTemplate? Select(IReadOnlyList<MixinRuleTemplate> rules, string side, string type) =>
        Select(rules, side, type, null, null, out _);

    private static int Score(string candidate, string type, string? targetKind, IReadOnlyCollection<string>? interfaces,
        IReadOnlyCollection<string>? mixins)
    {
        if (candidate == type)
            return 4;

        // `*:mixin:Json` matches a target that includes the mixin `Json`.
        if (candidate.StartsWith("*:mixin:", StringComparison.Ordinal))
            return mixins is not null && mixins.Contains(candidate[8..], StringComparer.Ordinal) ? 3 : -1;

        if (candidate.StartsWith("*:", StringComparison.Ordinal))
            return interfaces is not null && interfaces.Contains(candidate[2..], StringComparer.Ordinal) ? 3 : -1;

        if (candidate.StartsWith('?'))
            return targetKind is not null && candidate[1..] == targetKind ? 2 : -1;

        if (candidate == "*[]")
            return type.EndsWith("[]", StringComparison.Ordinal) ? 1 : -1;

        return candidate == "*" ? 0 : -1;
    }
}
