using System.Globalization;

namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// A plain value of a node as the text the assembly stores, with the full name of its type, and back. The culture is
// fixed, so a library built on one machine reads the same on another.
public static class GraphPrimitives
{
    public static (string Type, string Text) ToText(object? value) => value switch
    {
        null => (string.Empty, string.Empty),
        string text => (typeof(string).FullName!, text),
        char character => (typeof(char).FullName!, character.ToString()),
        bool flag => (typeof(bool).FullName!, flag ? "true" : "false"),
        IFormattable number => (value.GetType().FullName!, number.ToString(null, CultureInfo.InvariantCulture)),
        _ => throw new NotSupportedException($"The value of type '{value.GetType().FullName}' cannot be stored.")
    };

    public static object? FromText(string type, string text)
    {
        if (type.Length == 0)
            return null;

        var target = Type.GetType(type) ?? throw new InvalidOperationException($"The type '{type}' is not known.");

        if (target == typeof(string))
            return text;

        if (target == typeof(char))
            return text[0];

        if (target == typeof(bool))
            return text == "true";

        return Convert.ChangeType(text, target, CultureInfo.InvariantCulture);
    }

    // True when the type is one the reader can turn back into a value.
    public static bool IsKnown(string type) => type.Length == 0 || Type.GetType(type) is not null;
}
