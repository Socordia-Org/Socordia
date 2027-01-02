using System.Reflection;

namespace Socordia.Core.CompilerService;

/// <summary>
/// Consolidated reflection helpers for runtime attributes and their values.
/// </summary>
public sealed class RuntimeAttribute
{
    private RuntimeAttribute(CustomAttributeData data)
    {
        Data = data;
    }

    /// <summary>The reflected custom attribute data.</summary>
    public CustomAttributeData Data { get; }

    /// <summary>The fully qualified attribute type name.</summary>
    public string FullName => Data.AttributeType.FullName ?? Data.AttributeType.Name;

    /// <summary>Gets the first constructor argument, or null.</summary>
    public object? GetArgument(int index) =>
        index >= 0 && index < Data.ConstructorArguments.Count
            ? Data.ConstructorArguments[index].Value
            : null;

    /// <summary>Finds a named attribute argument by name.</summary>
    public object? GetNamedArgument(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return Data.NamedArguments
            .FirstOrDefault(argument => argument.MemberName == name)
            .TypedValue.Value;
    }

    /// <summary>Wraps all runtime attributes applied to a type.</summary>
    public static IReadOnlyList<RuntimeAttribute> FromType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.GetCustomAttributesData()
            .Select(data => new RuntimeAttribute(data))
            .ToList();
    }

    /// <summary>Gets the first runtime attribute of a type by full or simple name.</summary>
    public static RuntimeAttribute? Find(Type type, string name)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return FromType(type).FirstOrDefault(attribute =>
            string.Equals(attribute.FullName, name, StringComparison.Ordinal)
            || attribute.Data.AttributeType.Name == name);
    }

    /// <summary>Wraps all runtime attributes applied to a member.</summary>
    public static IReadOnlyList<RuntimeAttribute> FromMember(MemberInfo member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return member.GetCustomAttributesData()
            .Select(data => new RuntimeAttribute(data))
            .ToList();
    }

    /// <summary>Gets the first runtime attribute of a member by full or simple name.</summary>
    public static RuntimeAttribute? Find(MemberInfo member, string name)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return FromMember(member).FirstOrDefault(attribute =>
            string.Equals(attribute.FullName, name, StringComparison.Ordinal)
            || attribute.Data.AttributeType.Name == name);
    }
}
