namespace Socordia.Semantics.Symbols;

/// <summary>
/// The members a receiver type offers for a member lookup.
/// </summary>
/// <param name="Members">The matching members.</param>
/// <param name="Receiver">The receiver type the members were looked up on.</param>
/// <param name="Access">The access kind that was requested.</param>
/// <param name="Result">Whether the lookup succeeded, was incomplete, or found no members.</param>
public sealed record MemberResult(IReadOnlyList<MemberSymbol> Members, TypeSymbol? Receiver,
    MemberAccessKind Access, BindingResult Result)
{
    /// <summary>
    /// An empty result with no receiver and a failed binding result.
    /// </summary>
    public static MemberResult None => new([], null, MemberAccessKind.Instance, BindingResult.Error);
}
