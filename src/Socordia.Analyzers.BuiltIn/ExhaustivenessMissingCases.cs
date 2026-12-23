namespace Socordia.LSP.Analysis;

public sealed record ExhaustivenessMissingCases(ExhaustivenessMissingKind Kind, IReadOnlyList<string> Cases,
    string? EnumType, string? ResultType, string? ReturnType);
