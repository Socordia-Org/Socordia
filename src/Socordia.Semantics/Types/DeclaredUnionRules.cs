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

        return CaseConstructors(declared).Any(method => method.ParamSig[1].Type == from);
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
