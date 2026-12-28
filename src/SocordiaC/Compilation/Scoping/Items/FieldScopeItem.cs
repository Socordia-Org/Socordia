using Cilica.AsmIO;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC.Compilation.Scoping.Items;

public class FieldScopeItem : ScopeItem
{
    public FieldDesc Field { get; init; }
    public bool IsMutable => !Field.Attribs.HasFlag(FieldAttributes.InitOnly);
    public bool IsStatic => Field.IsStatic;

    public override TypeDesc Type => Field.Type;

    // The element names of a field declared with a named tuple type, or null when the field is not a named tuple. A field
    // of this compilation has them in the mapping; a field of another assembly has them in its attribute.
    public List<string?>? ElementNames => Mappings.FieldElementNames.TryGetValue(Field, out var names)
        ? names
        : FieldElementNamesFromAttribute(Field);

    // The names the TupleElementNamesAttribute of a field gives, or null when the field has none.
    public static List<string?>? FieldElementNamesFromAttribute(FieldDesc field)
    {
        if (field is not FieldDef definition)
        {
            return null;
        }

        var attribute = definition.GetCustomAttribs(false)
            .FirstOrDefault(data => data.Type.Name == "TupleElementNamesAttribute");

        return attribute?.Args.FirstOrDefault() is string[] names && names.Length > 0
            ? [.. names.Select(name => string.IsNullOrEmpty(name) ? null : name)]
            : null;
    }

    public void Deconstruct(out string name, out FieldDesc field, out bool isMutable, out bool isStatic)
    {
        name = Name;
        field = Field;
        isMutable = IsMutable;
        isStatic = IsStatic;
    }
}