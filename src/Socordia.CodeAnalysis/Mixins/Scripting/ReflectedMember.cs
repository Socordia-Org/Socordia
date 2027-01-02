namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A public field or property of a type.
internal sealed record ReflectedMember(string Name, string Type, bool CanWrite, bool IsStored,
    string Kind = "field", string Access = "public", bool IsStatic = false, IReadOnlyList<string>? Modifiers = null) : IScriptObject
{
    public bool TryGet(string property, out object? value)
    {
        (var found, value) = property switch
        {
            "name" => (true, (object?)Name),
            "type" => (true, Type),
            "canWrite" => (true, CanWrite),
            "isStored" => (true, IsStored),
            "kind" => (true, Kind),
            "access" => (true, Access),
            "isStatic" => (true, IsStatic),
            "modifiers" => (true, Modifiers ?? []),
            _ => (false, null)
        };
        return found;
    }
}
