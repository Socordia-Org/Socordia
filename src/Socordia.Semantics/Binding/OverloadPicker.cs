using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Binding;

/// <summary>
/// The strict selection outcome over already applicable overload candidates.
/// </summary>
/// <typeparam name="T">The candidate representation.</typeparam>
/// <param name="Selected">The unique winning candidate, or <see langword="null"/> when none or multiple matched.</param>
/// <param name="Matches">The competing applicable candidates at the winning tier.</param>
/// <param name="Result">Whether selection was unambiguous, ambiguous, or empty.</param>
public sealed record OverloadSelection<T>(T? Selected, IReadOnlyList<T> Matches, BindingResult Result)
    where T : class;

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

    /// <summary>
    /// Strictly selects a unique overload from already applicable candidates: exact matches beat conversion matches,
    /// and an optional tie-breaker rank narrows ties (for example normal form over expanded <c>params</c>, then fewer
    /// omitted optional parameters). Remaining ties are reported as <see cref="BindingResult.Ambiguous"/> with
    /// <see langword="null"/> selected instead of picking the first candidate.
    /// </summary>
    /// <param name="candidates">The applicable candidates.</param>
    /// <param name="isExact">Decides whether a candidate matches as written.</param>
    /// <param name="tieBreaker">Optional secondary ranking key; smaller values are preferred.</param>
    public static OverloadSelection<T> SelectStrict<T>(IReadOnlyList<T> candidates, Func<T, bool> isExact,
        Func<T, (int FormRank, int OmittedOptionalCount)>? tieBreaker = null) where T : class
    {
        if (candidates.Count == 0)
            return new OverloadSelection<T>(null, [], BindingResult.Error);

        var exact = ExactMatches(candidates, isExact);
        var tier = exact.Count > 0 ? exact : candidates;

        if (tier.Count == 1)
            return new OverloadSelection<T>(tier[0], tier, BindingResult.Success);

        if (tieBreaker is not null)
        {
            var ranked = NarrowByRank(tier, candidate => tieBreaker(candidate).FormRank);
            if (ranked.Count > 1)
                ranked = NarrowByRank(ranked, candidate => tieBreaker(candidate).OmittedOptionalCount);

            tier = ranked;
        }

        return tier.Count == 1
            ? new OverloadSelection<T>(tier[0], tier, BindingResult.Success)
            : new OverloadSelection<T>(null, tier, BindingResult.Ambiguous);
    }

    private static IReadOnlyList<T> NarrowByRank<T>(IReadOnlyList<T> candidates, Func<T, int> rankOf) where T : class
    {
        var bestRank = int.MaxValue;
        var best = new List<T>();

        foreach (var candidate in candidates)
        {
            var rank = rankOf(candidate);
            if (rank < bestRank)
            {
                bestRank = rank;
                best.Clear();
                best.Add(candidate);
            }
            else if (rank == bestRank)
            {
                best.Add(candidate);
            }
        }

        return best;
    }
}
