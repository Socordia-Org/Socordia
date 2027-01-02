namespace Socordia.CodeAnalysis.Mixins.Scripting;

// A method a type declares.
internal sealed record ReflectedMethod(string Name, bool IsStatic, string ReturnType, IReadOnlyList<ReflectedParameter> Parameters,
    bool IsOperator = false, string Access = "public", IReadOnlyList<string>? Modifiers = null) : IScriptObject
{
    public bool TryGet(string property, out object? value)
    {
        (var found, value) = property switch
        {
            "name" => (true, (object?)Name),
            "isStatic" => (true, IsStatic),
            "returnType" => (true, ReturnType),
            "parameters" => (true, Parameters),
            "isOperator" => (true, IsOperator),
            "access" => (true, Access),
            "modifiers" => (true, Modifiers ?? []),
            _ => (false, null)
        };
        return found;
    }
}
