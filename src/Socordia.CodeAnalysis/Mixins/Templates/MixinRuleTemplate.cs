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
    // The rule that fits a declared type: an exact type name first, then the array rule, then the rule for any type.
    public static MixinRuleTemplate? Select(IReadOnlyList<MixinRuleTemplate> rules, string side, string type)
    {
        var forSide = rules.Where(rule => rule.Side == side).ToList();

        foreach (var rule in forSide)
        {
            if (rule.Types.Any(candidate => candidate == type))
                return rule;
        }

        if (type.EndsWith("[]", StringComparison.Ordinal)
            && forSide.FirstOrDefault(rule => rule.Types.Contains("*[]")) is { } array)
        {
            return array;
        }

        return forSide.FirstOrDefault(rule => rule.Types.Contains("*"));
    }
}
