namespace Socordia.Semantics.Binding;

// Chooses an overload from already applicable candidates: an exact match wins over one that only converts, and the
// first candidate is the fallback when no overload matches exactly.
public static class OverloadPicker
{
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

    // Every candidate that matches as written, for callers that report two of them as ambiguous instead of picking one.
    public static IReadOnlyList<T> ExactMatches<T>(IReadOnlyList<T> candidates, Func<T, bool> isExact) where T : class =>
        [.. candidates.Where(isExact)];
}
