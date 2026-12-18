namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// A list. The type of its elements is kept, because a property is read back with the exact type of the list.
public sealed record ListValue(string ElementType, IReadOnlyList<SyntaxValue> Items) : SyntaxValue;
