namespace Socordia.Semantics.Symbols;

/// <summary>
/// How one argument of a call maps onto a parameter of the chosen overload.
/// </summary>
/// <param name="Position">The zero-based argument index in the call.</param>
/// <param name="Parameter">The parameter the argument binds to.</param>
/// <param name="Named">The name the argument was written with, when it was written by name.</param>
public sealed record ArgumentMapping(int Position, ParameterSymbol? Parameter, string? Named = null);
