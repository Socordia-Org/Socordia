namespace Socordia.Core.CompilerService.Templates;

// A string, a number, a flag or a character, or null. The value is kept as text with the full name of its type, so
// the compiler writes it as a string constant and reads it back with the same type.
public sealed class GraphPrimitive(string? type, string? text) : GraphValue
{
    // The full name of the type, or null for a null value.
    public string? Type { get; } = type;

    public string? Text { get; } = text;
}
