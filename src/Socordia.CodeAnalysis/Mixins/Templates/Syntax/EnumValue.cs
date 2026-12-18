namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// A member of an enum, by the full name of the enum and the name of the member.
public sealed record EnumValue(string EnumType, string Member) : SyntaxValue;
