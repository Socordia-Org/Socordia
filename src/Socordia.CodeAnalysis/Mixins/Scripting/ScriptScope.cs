namespace Socordia.CodeAnalysis.Mixins.Scripting;

// The variables of a script. A spliced quote sees the variables of the code that splices it.
internal sealed class ScriptScope(ScriptScope? parent = null)
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    private readonly ScriptScope? _parent = parent;

    public void Declare(string name, object? value) => _values[name] = value;

    public void Assign(string name, object? value)
    {
        for (var scope = this; scope is not null; scope = scope._parent)
        {
            if (!scope._values.ContainsKey(name))
                continue;

            scope._values[name] = value;
            return;
        }

        throw new ScriptException($"'{name}' is set before it is declared with '$let'.");
    }

    public bool TryGet(string name, out object? value)
    {
        for (var scope = this; scope is not null; scope = scope._parent)
        {
            if (scope._values.TryGetValue(name, out value))
                return true;
        }

        value = null;
        return false;
    }
}
