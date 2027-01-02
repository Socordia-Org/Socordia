namespace Socordia.CodeAnalysis.Mixins.Scripting;

internal sealed record ReflectedEvent(string Name, string HandlerType) : IScriptObject
{
    public bool TryGet(string property, out object? value)
    {
        (var found, value) = property switch
        {
            "name" => (true, (object?)Name),
            "handlerType" => (true, HandlerType),
            _ => (false, null)
        };
        return found;
    }
}
