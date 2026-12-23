namespace Socordia.Semantics.Symbols;

/// <summary>
/// The result of asking for the type of an expression or declaration.
/// </summary>
/// <param name="Type">The type as written, or <see langword="null"/> when it is unknown.</param>
/// <param name="ConvertedType">The type after any implicit conversion, if one was applied.</param>
/// <param name="Result">Whether the type query succeeded, was incomplete, or failed.</param>
public sealed record TypeInfo(TypeSymbol? Type, TypeSymbol? ConvertedType, BindingResult Result)
{
    /// <summary>
    /// The display text of <see cref="Type"/>, or <see langword="null"/> when no type is known.
    /// </summary>
    public string? Display => Type?.Display;

    /// <summary>
    /// An empty result with no type and a failed binding result.
    /// </summary>
    public static TypeInfo None => new(null, null, BindingResult.Error);

    /// <summary>
    /// Creates a result for a resolved type, or returns <see cref="None"/> when the type is <see langword="null"/>.
    /// </summary>
    /// <param name="type">The resolved type.</param>
    /// <param name="result">The binding result to report when a type is present.</param>
    public static TypeInfo Of(TypeSymbol? type, BindingResult result = BindingResult.Success) =>
        type is null ? new TypeInfo(null, null, BindingResult.Error) : new TypeInfo(type, type, result);
}
