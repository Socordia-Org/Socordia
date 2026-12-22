namespace Socordia.Semantics.Symbols;

public sealed record MemberResult(IReadOnlyList<MemberSymbol> Members, TypeSymbol? Receiver,
    MemberAccessKind Access, BindingResult Result)
{
    public static MemberResult None => new([], null, MemberAccessKind.Instance, BindingResult.Error);
}
