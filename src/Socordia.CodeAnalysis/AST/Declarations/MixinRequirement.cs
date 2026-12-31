namespace Socordia.CodeAnalysis.AST.Declarations;

// A member signature a mixin requires from its target, such as `func Clone() -> Self;` or `prop Count: i32;`.
// Interfaces stay in MixinDeclaration.Requirements; this covers the members after `requires`.
public sealed record MixinRequirement(
    string Kind,
    string Name,
    string Type,
    IReadOnlyList<string> Parameters,
    string Text)
{
    public static MixinRequirement Interface(string name) => new("interface", name, "", [], name);

    public static MixinRequirement Field(string name, string type) =>
        new("field", name, type, [], $"let {name}: {type}");

    public static MixinRequirement Property(string name, string type) =>
        new("property", name, type, [], $"prop {name}: {type}");

    public static MixinRequirement Event(string name, string handlerType) =>
        new("event", name, handlerType, [], $"event {name}: {handlerType}");

    public static MixinRequirement Function(string name, IReadOnlyList<string> parameterNames,
        IReadOnlyList<string> parameterTypes, string returnType)
    {
        var parameters = parameterNames.Zip(parameterTypes)
            .Select(pair => pair.First + ": " + pair.Second)
            .ToList();

        var text = parameterNames.Count == 0
            ? $"func {name}() -> {returnType}"
            : $"func {name}({string.Join(", ", parameters)}) -> {returnType}";

        return new MixinRequirement("function", name, returnType, parameterTypes, text);
    }
}
