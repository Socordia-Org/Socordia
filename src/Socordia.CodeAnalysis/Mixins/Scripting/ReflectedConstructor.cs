namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A constructor of a type.
internal sealed record ReflectedConstructor(IReadOnlyList<ReflectedParameter> Parameters) : IScriptObject
{
    public bool TryGet(string property, out object? value)
    {
        (var found, value) = property switch
        {
            "parameters" => (true, (object?)Parameters),
            _ => (false, null)
        };
        return found;
    }
}
