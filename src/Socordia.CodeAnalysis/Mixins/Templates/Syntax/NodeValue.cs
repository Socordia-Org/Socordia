namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// A node of the syntax tree held as a property, such as a type name.
public sealed record NodeValue(TemplateSyntax Node) : SyntaxValue;
