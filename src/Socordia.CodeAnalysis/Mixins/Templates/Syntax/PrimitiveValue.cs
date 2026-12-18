namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// A string, a number or a flag, or null.
public sealed record PrimitiveValue(object? Value) : SyntaxValue;
