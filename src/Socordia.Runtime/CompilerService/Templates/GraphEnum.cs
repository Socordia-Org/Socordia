namespace Socordia.Core.CompilerService.Templates;

// A member of an enum, by the full name of the enum and the name of the member.
public sealed class GraphEnum(string enumType, string member) : GraphValue
{
    public string EnumType { get; } = enumType;

    public string Member { get; } = member;
}
