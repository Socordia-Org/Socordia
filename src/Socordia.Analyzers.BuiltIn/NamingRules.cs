using System.Text.RegularExpressions;

namespace Socordia.LSP.Analysis;

// The naming rule of one kind of name: the prefix it starts with, the suffix it ends with and the casing of the part between. The casings are `pascal`,
// `camel`, `snake` (lower_case) and `upper_snake` (UPPER_CASE). Any other value leaves the casing alone.
public static class NamingRules
{
    // A boundary between words: `myName` splits before `N`, and `HTTPServer` splits before `S`.
    private static readonly Regex WordBoundary = new(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", RegexOptions.Compiled);

    // The name corrected to the rule, or null when the name already follows it. The prefix and the suffix are kept as
    // they are; the casing applies to the part between them.
    public static string? Correct(string name, string prefix, string suffix, string casing)
    {
        var start = name.StartsWith(prefix, StringComparison.Ordinal) ? prefix.Length : 0;
        var end = name.Length - (name.EndsWith(suffix, StringComparison.Ordinal) && name.Length - suffix.Length >= start ? suffix.Length : 0);
        var middle = name[start..end];
        if (middle.Length == 0)
            return null;

        var corrected = prefix + ApplyCasing(middle, casing) + suffix;
        return corrected == name ? null : corrected;
    }

    // Leading and trailing underscores are kept, so `_value` stays `_value` in camel case.
    private static string ApplyCasing(string text, string casing)
    {
        var middle = text.Trim('_');
        if (middle.Length == 0)
            return text;

        var lead = text.Length - text.TrimStart('_').Length;
        var trail = text.Length - text.TrimEnd('_').Length;
        var words = Words(middle);

        var joined = casing.Trim().ToLowerInvariant() switch
        {
            "pascal" => string.Concat(words.Select(Capitalize)),
            "camel" => words[0] + string.Concat(words.Skip(1).Select(Capitalize)),
            "snake" => string.Join('_', words),
            "upper_snake" => string.Join('_', words).ToUpperInvariant(),
            _ => null
        };

        return joined is null ? text : new string('_', lead) + joined + new string('_', trail);
    }

    private static List<string> Words(string text) =>
        WordBoundary.Replace(text, "_").Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.ToLowerInvariant())
            .ToList();

    private static string Capitalize(string word) => char.ToUpperInvariant(word[0]) + word[1..];
}