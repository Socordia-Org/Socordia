namespace Socordia.Semantics.Symbols;

public sealed record TypeInfo(TypeSymbol? Type, TypeSymbol? ConvertedType, BindingResult Result)
{
    public string? Display => Type?.Display;

    public static TypeInfo None => new(null, null, BindingResult.Error);

    public static TypeInfo Of(TypeSymbol? type, BindingResult result = BindingResult.Success) =>
        type is null ? new TypeInfo(null, null, BindingResult.Error) : new TypeInfo(type, type, result);
}
