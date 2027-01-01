namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A parameter of a constructor or method.
internal sealed record ReflectedParameter(string Name, string Type) : IScriptObject
{
    public bool TryGet(string property, out object? value)
    {
        (var found, value) = property switch
        {
            "name" => (true, (object?)Name),
            "type" => (true, Type),
            _ => (false, null)
        };
        return found;
    }
}
