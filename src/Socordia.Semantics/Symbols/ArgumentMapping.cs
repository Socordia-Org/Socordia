namespace Socordia.Semantics.Symbols;

/// <summary>
/// How one argument of a call maps onto a parameter of the chosen overload.
/// </summary>
/// <param name="Position">The zero-based argument index in the call.</param>
/// <param name="Parameter">The parameter the argument binds to.</param>
/// <param name="Named">The name the argument was written with, when it was written by name.</param>
/// <param name="TargetType">The effective target type for the argument, using the element type when expanded into a <c>params</c> parameter.</param>
/// <param name="IsParamsElement"><see langword="true"/> when the argument binds as an individual element of a <c>params</c> parameter.</param>
public sealed record ArgumentMapping(int Position, ParameterSymbol? Parameter, string? Named = null,
    TypeSymbol? TargetType = null, bool IsParamsElement = false);
