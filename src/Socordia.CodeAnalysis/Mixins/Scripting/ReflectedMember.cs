namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A public field or property of a type.
internal sealed record ReflectedMember(string Name, string Type, bool CanWrite, bool IsStored) : IScriptObject
{
    public bool TryGet(string property, out object? value)
    {
        (var found, value) = property switch
        {
            "name" => (true, (object?)Name),
            "type" => (true, Type),
            "canWrite" => (true, CanWrite),
            "isStored" => (true, IsStored),
            _ => (false, null)
        };
        return found;
    }
}
