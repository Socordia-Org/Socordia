namespace Socordia.Core.CompilerService;

// Marks a generic type parameter that has a default type, so a consumer that refers to the type with fewer type
// arguments can fill in the default. `Parameter` is the name of the type parameter and `Type` the default written in
// Socordia, such as `string`.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Method,
    AllowMultiple = true)]
public class TypeParameterDefaultAttribute : Attribute
{
    public TypeParameterDefaultAttribute(string parameter, string type)
    {
        Parameter = parameter;
        Type = type;
    }

    public string Parameter { get; }

    public string Type { get; }
}
