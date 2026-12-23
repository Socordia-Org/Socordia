namespace Socordia.Semantics.Symbols;

/// <summary>
/// One parameter of a callable, whether declared in source or reflected from a library.
/// </summary>
/// <param name="Name">The name used for named arguments and hover.</param>
/// <param name="Type">The declared parameter type, when it is known.</param>
/// <param name="Position">The zero-based position in the parameter list.</param>
/// <param name="IsOptional"><see langword="true"/> when the caller may omit the argument.</param>
/// <param name="IsOut"><see langword="true"/> when the parameter is an <c>out</c> parameter.</param>
/// <param name="IsParams"><see langword="true"/> when the parameter is the trailing <c>params</c> parameter.</param>
public sealed record ParameterSymbol(string Name, TypeSymbol? Type, int Position, bool IsOptional = false,
    bool IsOut = false, bool IsParams = false);
