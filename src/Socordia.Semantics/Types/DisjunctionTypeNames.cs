using System.Collections.Generic;
using System.Linq;

namespace Socordia.Semantics.Types;

/// <summary>
/// Shared naming and parsing rules for written disjunction types such as <c>string | i32</c> and the anonymous union
/// types the compiler generates for them.
/// </summary>
public static class DisjunctionTypeNames
{
    /// <summary>The namespace that holds generated anonymous union types.</summary>
    public const string AnonymousNamespace = "Socordia.Anonymous";

    /// <summary>The prefix of a generated anonymous union type name.</summary>
    public const string AnonymousPrefix = "Union$";

    /// <summary>
    /// Reads the member type names from a written disjunction such as <c>string | i32</c>. A <c>|</c> inside generic
    /// arguments or parentheses does not split the type.
    /// </summary>
    /// <param name="text">The type text to inspect.</param>
    /// <param name="members">The member type names in written order when the text is a disjunction.</param>
    public static bool TryParse(string text, out IReadOnlyList<string> members)
    {
        var result = new List<string>();
        var start = 0;
        var angles = 0;
        var parentheses = 0;
        var brackets = 0;

        for (var index = 0; index < text.Length; index++)
        {
            switch (text[index])
            {
                case '<':
                    angles++;
                    break;
                case '>':
                    if (angles > 0)
                        angles--;
                    break;
                case '(':
                    parentheses++;
                    break;
                case ')':
                    if (parentheses > 0)
                        parentheses--;
                    break;
                case '[':
                    brackets++;
                    break;
                case ']':
                    if (brackets > 0)
                        brackets--;
                    break;
                case '|' when angles == 0 && parentheses == 0 && brackets == 0:
                    var part = text[start..index].Trim();
                    if (part.Length == 0)
                    {
                        members = [];
                        return false;
                    }

                    result.Add(part);
                    start = index + 1;
                    break;
            }
        }

        if (result.Count == 0)
        {
            members = [];
            return false;
        }

        var last = text[start..].Trim();
        if (last.Length == 0)
        {
            members = [];
            return false;
        }

        result.Add(last);
        members = result;
        return true;
    }

    /// <summary>
    /// Returns the distinct member names of a disjunction in the sorted order used for the generated type name.
    /// </summary>
    /// <param name="memberNames">The member type names.</param>
    public static IReadOnlyList<string> CanonicalMemberNames(IEnumerable<string> memberNames) =>
        memberNames.Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Returns the written display of a disjunction with its member names sorted and made distinct.
    /// </summary>
    /// <param name="memberNames">The member type names.</param>
    public static string Display(IEnumerable<string> memberNames) =>
        string.Join(" | ", CanonicalMemberNames(memberNames));

    /// <summary>
    /// Returns the generated anonymous union name for a disjunction, such as <c>Union$i32|string</c>.
    /// </summary>
    /// <param name="memberNames">The member type names.</param>
    public static string AnonymousName(IEnumerable<string> memberNames) =>
        AnonymousPrefix + string.Join("|", CanonicalMemberNames(memberNames));

    /// <summary>
    /// Checks whether a metadata type name names a generated anonymous union.
    /// </summary>
    /// <param name="name">The metadata type name.</param>
    public static bool IsAnonymousName(string name) =>
        name.StartsWith(AnonymousPrefix, StringComparison.Ordinal);
}
