namespace Socordia.CodeAnalysis.AST;

// Text rules for dotted names, shared by the analyzers, macro and mixin expansion and the semantics binder.
public static class NameText
{
    public static string Qualify(string? @namespace, string name) =>
        string.IsNullOrEmpty(@namespace) ? name : $"{@namespace}.{name}";

    public static (string Last, string? Prefix) SplitLastSegment(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot < 0 ? (name, null) : (name[(dot + 1)..], name[..dot]);
    }

    public static string LastSegment(string name) => SplitLastSegment(name).Last;

    public static string StripArity(string name)
    {
        var tick = name.IndexOf('`');
        return tick < 0 ? name : name[..tick];
    }

    public static string? ArrayElementType(string typeName) =>
        typeName.EndsWith("[]", StringComparison.Ordinal) && !typeName.Contains(',') ? typeName[..^2] : null;

    public static string WithoutTypeArguments(string name)
    {
        var open = name.IndexOf('<');
        return open < 0 ? name : name[..open];
    }

    public static string SimpleTypeName(string? typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
            return string.Empty;

        var name = WithoutTypeArguments(typeName.Trim());
        var colon = name.LastIndexOf("::", StringComparison.Ordinal);
        if (colon >= 0)
            name = name[(colon + 2)..];
        return LastSegment(name).Trim();
    }

    public static bool IsSimpleIdentifier(string name) =>
        name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_')
                        && name.All(c => char.IsLetterOrDigit(c) || c == '_');

    public static bool TryGetTypeArguments(string name, out List<string> arguments)
    {
        var open = name.IndexOf('<');
        if (open < 0 || !name.EndsWith('>'))
        {
            arguments = [];
            return false;
        }

        arguments = SplitTypeArguments(name[(open + 1)..^1]);
        return true;
    }

    // Splits the text between the angle brackets at the commas that are not inside a nested `<...>`.
    public static List<string> SplitTypeArguments(string text)
    {
        var arguments = new List<string>();
        var depth = 0;
        var start = 0;

        for (var index = 0; index < text.Length; index++)
        {
            switch (text[index])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    depth--;
                    break;
                case ',' when depth == 0:
                    arguments.Add(text[start..index].Trim());
                    start = index + 1;
                    break;
            }
        }

        arguments.Add(text[start..].Trim());
        return arguments;
    }
}
