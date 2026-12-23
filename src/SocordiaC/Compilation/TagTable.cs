using Cilica.AsmIO;

namespace SocordiaC.Compilation;

// The tags known to the current compilation: the standard set plus every `tag` declaration of the program. A name may
// have several overloads, one per base type; resolution picks the one that fits the type a tag is used on.
public static class TagTable
{
    private static readonly Dictionary<string, List<TagDefinition>> _tags = new(StringComparer.Ordinal);

    // Resets the table for a new compilation. The tags themselves come from the referenced Socordia.Base assembly and
    // the `tag` declarations of the program.
    public static void Reset()
    {
        _tags.Clear();
    }

    public static IEnumerable<TagDefinition> All => _tags.Values.SelectMany(overloads => overloads);

    public static bool Exists(string name) => _tags.ContainsKey(name);

    public static bool HasStandard(string name) =>
        _tags.TryGetValue(name, out var overloads) && overloads.Any(item => item.IsStandard);

    public static bool TryGet(string name, out TagDefinition? tag)
    {
        if (_tags.TryGetValue(name, out var overloads))
        {
            tag = overloads[0];
            return true;
        }

        tag = null;
        return false;
    }

    public static bool TryRegister(TagDefinition definition, out TagDefinition? existing)
    {
        if (!_tags.TryGetValue(definition.Name, out var overloads))
        {
            _tags[definition.Name] = [definition];
            existing = null;
            return true;
        }

        var signature = SignatureOf(definition);
        existing = overloads.FirstOrDefault(item => SignatureOf(item) == signature);
        if (existing is not null)
        {
            return false;
        }

        overloads.Add(definition);
        return true;
    }

    public static TagDefinition? Resolve(string name, TypeDesc baseType, TypeDef? containingType)
    {
        if (!_tags.TryGetValue(name, out var overloads))
        {
            return null;
        }

        foreach (var definition in overloads)
        {
            if (definition.StandardKind is { } kind && TagRules.Allows(kind, baseType))
            {
                return definition;
            }
        }

        return overloads.FirstOrDefault(definition =>
            definition.StandardKind is null && TagRules.MatchesBaseType(definition, baseType, containingType));
    }

    private static string SignatureOf(TagDefinition definition) => definition.BaseTypeName?.ToString() ?? string.Empty;
}
