namespace Socordia.CodeAnalysis.AST.Literals;

// Literal text of an interpolated string, with escapes already applied.
public sealed class InterpolatedStringText(string text) : InterpolatedStringPart
{
    public string Text { get; } = text;
}
