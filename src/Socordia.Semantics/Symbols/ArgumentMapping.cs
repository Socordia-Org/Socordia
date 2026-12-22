namespace Socordia.Semantics.Symbols;

// How one argument of a call maps onto a parameter of the chosen overload. `Position` is the argument index; when the
// argument was written by name, `Named` holds that name.
public sealed record ArgumentMapping(int Position, ParameterSymbol? Parameter, string? Named = null);
