namespace Socordia.Core.CompilerService;

// Marks the type a `tag` declaration compiles to. The condition lives in the type's static `Evaluate` methods, one
// overload per declared base type, so the attribute carries only the declaration's name and base type.
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class TagAttribute : Attribute
{
    public TagAttribute(string name, string baseType, string parameterName, string typeParameters)
    {
        Name = name;
        BaseType = baseType;
        ParameterName = parameterName;
        TypeParameters = typeParameters;
    }

    // The tag as written in source, for example `port`.
    public string Name { get; }

    // The declared base type as written, for example `i32` or `System.Collections.Generic.IList<T>`.
    public string BaseType { get; }

    // The value parameter the condition uses, for example `value`.
    public string ParameterName { get; }

    // The comma-separated type parameter names as written, for example `K,V`; empty for a non-generic declaration.
    public string TypeParameters { get; }
}
