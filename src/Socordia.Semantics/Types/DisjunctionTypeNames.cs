using System.Collections.Generic;
using System.Linq;
using Socordia.CodeAnalysis.AST;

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

    /// <summary>Removes grouping parentheses that enclose the whole type text.</summary>
    public static string StripParentheses(string text) => DisjunctionTypeText.StripParentheses(text);

    /// <summary>Reads the written members of a disjunction, preserving nested member text.</summary>
    public static bool TryParse(string text, out IReadOnlyList<string> members) => DisjunctionTypeText.TryParse(text, out members);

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
