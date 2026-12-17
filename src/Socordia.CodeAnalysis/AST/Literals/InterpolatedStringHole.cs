namespace Socordia.CodeAnalysis.AST.Literals;

// A hole `{value,alignment:format}` of an interpolated string. Alignment and format are optional and kept as written.
public sealed class InterpolatedStringHole(AstNode value, AstNode? alignment, string? format) : InterpolatedStringPart
{
    public AstNode Value { get; } = value;
    public AstNode? Alignment { get; } = alignment;
    public string? Format { get; } = format;
}
