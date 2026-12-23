using Cilica.AsmIO;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Reads the <c>TypeParameterDefaultAttribute</c> the compiler writes onto generic definitions, shared by the type
/// name binder and the method-call binder so both read defaults from the same place.
/// </summary>
public static class TypeParameterDefaults
{
    private const string AnnotationNamespace = "Socordia.Core.CompilerService";
    private const string AttributeName = "TypeParameterDefaultAttribute";

    /// <summary>
    /// The type parameters of a generic method, in declaration order.
    /// </summary>
    /// <param name="method">The method description.</param>
    public static IReadOnlyList<GenericParamType> MethodParameters(MethodDesc method) =>
        [.. method.GenericParams.OfType<GenericParamType>().Where(parameter => parameter.IsMethodParam)];

    /// <summary>
    /// The default text of the type parameter at the given index of a type definition, or <see langword="null"/> when
    /// the parameter has none.
    /// </summary>
    /// <param name="definition">The generic type definition.</param>
    /// <param name="index">The index of the type parameter.</param>
    public static string? AttributeText(TypeDef definition, int index)
    {
        var parameter = definition.GenericParams[index].Name;

        return definition.GetCustomAttribs()
            .Where(a => a.Type is { Namespace: AnnotationNamespace, Name: AttributeName }
                        && a.Args is [string name, string text] && name == parameter)
            .Select(a => (string)a.Args[1]!)
            .FirstOrDefault();
    }

    /// <summary>
    /// Whether a type parameter of a generic method has a default, which the <c>TypeParameterDefaultAttribute</c> on
    /// the method says. A method from a compiled assembly is read the same way.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="index">The index of the type parameter in declaration order.</param>
    public static bool MethodHasDefault(MethodDesc method, int index) =>
        MethodAttributeText(method, MethodParameters(method)[index].Name) is not null;

    /// <summary>
    /// The default text of a type parameter of a generic method, or <see langword="null"/> when it has none.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="parameterName">The name of the type parameter.</param>
    public static string? MethodAttributeText(MethodDesc method, string parameterName) =>
        method is MethodDef definition
            ? definition.GetCustomAttribs()
                .Where(a => a.Type is { Namespace: AnnotationNamespace, Name: AttributeName }
                            && a.Args is [string name, string text] && name == parameterName)
                .Select(a => (string)a.Args[1]!)
                .FirstOrDefault()
            : null;
}
