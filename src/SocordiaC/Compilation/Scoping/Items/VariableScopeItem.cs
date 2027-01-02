using Cilica.AsmIO;
using Cilica.IR;

namespace SocordiaC.Compilation.Scoping.Items;

public class VariableScopeItem : ScopeItem
{
    public LocalSlot Slot { get; set; }

    // True for a `using let` binding. Scope cleanup disposes it instead of a destructor.
    public bool IsUsingDeclaration { get; set; }

    // The field of the box that holds the value, when the variable lives in a box. The slot then holds the box, and the
    // value is read and written through this field, so a lambda that captured the box sees the same variable.
    public FieldDef? BoxField { get; set; }

    public override TypeDesc Type => BoxField?.Type ?? Slot.Type;

    // The element names of a declared tuple type, in order, or null when the variable is not a named tuple.
    public List<string?>? ElementNames { get; set; }

    public void Deconstruct(out string name, out bool isMutable)
    {
        name = Name;
        isMutable = IsMutable;
    }
}