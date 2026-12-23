namespace Socordia.Semantics.Binding;

/// <summary>
/// Chooses an overload from already applicable candidates: an exact match wins over one that only converts, and the
/// first candidate is the fallback when no overload matches exactly.
/// </summary>
public static class OverloadPicker
{
    /// <summary>
    /// Returns the first candidate that matches exactly, or the first candidate when none does, or
    /// <see langword="null"/> when there are no candidates.
    /// </summary>
    /// <param name="candidates">The applicable candidates in declaration order.</param>
    /// <param name="isExact">Decides whether a candidate matches as written.</param>
    public static T? PickExactFirst<T>(IReadOnlyList<T> candidates, Func<T, bool> isExact) where T : class
    {
        if (candidates.Count == 0)
            return null;

        foreach (var candidate in candidates)
        {
            if (isExact(candidate))
                return candidate;
        }

        return candidates[0];
    }

    /// <summary>
    /// Returns every candidate that matches as written, for callers that report two of them as ambiguous instead of
    /// picking one.
    /// </summary>
    /// <param name="candidates">The applicable candidates.</param>
    /// <param name="isExact">Decides whether a candidate matches as written.</param>
    public static IReadOnlyList<T> ExactMatches<T>(IReadOnlyList<T> candidates, Func<T, bool> isExact) where T : class =>
        [.. candidates.Where(isExact)];
}
