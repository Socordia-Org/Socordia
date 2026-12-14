namespace Socordia.Core.CompilerService.Templates;

// Text that the expansion copies as it stands.
public sealed class Literal(string text) : Fragment
{
    public string Text { get; } = text;
}