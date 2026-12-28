using Cilica.AsmIO;

namespace Socordia.Semantics.Types;

/// <summary>
/// The rules for a union that the program declares, such as <c>union Either&lt;T&gt;(T, string);</c>. Such a union is a
/// struct with the union attribute, and a value of one of its case types fits it through the constructor of that case.
/// </summary>
public static class DeclaredUnionRules
{
    /// <summary>
    /// Whether a value of the given type fits the target, which is a declared union or a specialization of a generic one.
    /// </summary>
    /// <param name="target">The type the value is assigned to.</param>
    /// <param name="from">The type of the value.</param>
    public static bool Accepts(TypeDesc target, TypeDesc from)
    {
        if (target is not TypeDefOrSpec declared || !IsDeclaredUnion(declared.Definition))
        {
            return false;
        }

        return CaseConstructors(declared).Any(method => CaseType(declared, method.ParamSig[1].Type) == from);
    }

    /// <summary>
    /// The case types of a declared union as the given type sees them. A specialization binds the type parameters of
    /// its definition, so its case <c>Payload&lt;T&gt;</c> of <c>Maybe&lt;T&gt;</c> is <c>Payload&lt;i32&gt;</c> for
    /// <c>Maybe&lt;i32&gt;</c>. A non-generic union or its definition gives its case types unchanged.
    /// </summary>
    public static IEnumerable<TypeDesc> CaseTypesOf(TypeDefOrSpec declared) =>
        CaseConstructors(declared).Select(method => CaseType(declared, method.ParamSig[1].Type));

    // A case of a specialization names the type parameters of the definition, such as `Payload<T>` in `Maybe<T>`. The
    // specialization `Maybe<i32>` binds `T` to `i32`, so the case type it accepts is `Payload<i32>`.
    private static TypeDesc CaseType(TypeDefOrSpec declared, TypeDesc caseType)
    {
        if (declared is not TypeSpec spec)
        {
            return caseType;
        }

        var parameters = spec.Definition.GenericParams;

        return Substitute(caseType, parameters, spec.GenericParams);
    }

    private static TypeDesc Substitute(TypeDesc type, IReadOnlyList<TypeDesc> parameters, IReadOnlyList<TypeDesc> arguments)
    {
        switch (type)
        {
            case GenericParamType parameter:
            {
                var index = IndexOf(parameters, parameter);
                return index >= 0 && index < arguments.Count ? arguments[index] : type;
            }

            case TypeSpec nested:
            {
                var changed = false;
                var replaced = new List<TypeDesc>(nested.GenericParams.Count);

                foreach (var argument in nested.GenericParams)
                {
                    var substituted = Substitute(argument, parameters, arguments);
                    changed |= !ReferenceEquals(substituted, argument);
                    replaced.Add(substituted);
                }

                return changed ? nested.Definition.GetSpec([.. replaced]) : nested;
            }

            default:
                return type;
        }
    }

    private static int IndexOf(IReadOnlyList<TypeDesc> parameters, TypeDesc parameter)
    {
        for (var index = 0; index < parameters.Count; index++)
        {
            if (ReferenceEquals(parameters[index], parameter))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// The constructors of a declared union that take one case value. A specialization of a generic union gives its own
    /// constructors, with the type arguments substituted, so a case of <c>Either&lt;i32&gt;</c> takes an <c>i32</c>.
    /// </summary>
    public static IEnumerable<MethodDesc> CaseConstructors(TypeDefOrSpec declared)
    {
        IEnumerable<MethodDesc> methods = declared is TypeSpec spec ? spec.Methods : declared.Definition.Methods;

        return methods.Where(method => method.IsConstructor && method.ParamSig.Count == 2);
    }

    private static bool IsDeclaredUnion(TypeDef type) =>
        type.GetCustomAttribs(false).Any(attribute => attribute.Type.Name == "UnionAttribute");
}
