namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A mixin another type includes, as written.
internal sealed record ReflectedMixin(IReadOnlyList<string> TypeArguments, IReadOnlyList<string> Arguments) : IScriptObject
{
    public bool TryGet(string property, out object? value)
    {
        (var found, value) = property switch
        {
            "typeArguments" => (true, (object?)TypeArguments),
            "arguments" => (true, Arguments),
            _ => (false, null)
        };
        return found;
    }
}
