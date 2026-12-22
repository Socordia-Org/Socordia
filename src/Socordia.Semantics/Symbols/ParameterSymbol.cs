namespace Socordia.Semantics.Symbols;

public sealed record ParameterSymbol(string Name, TypeSymbol? Type, int Position, bool IsOptional = false,
    bool IsOut = false, bool IsParams = false);
