using Cilica.AsmIO;
using Cilica.IR;

namespace SocordiaC.Compilation.Scoping.Items;

public class VariableScopeItem : ScopeItem
{
    public LocalSlot Slot { get; set; }

    public override TypeDesc Type => Slot.Type;

    public void Deconstruct(out string name, out bool isMutable)
    {
        name = Name;
        isMutable = IsMutable;
    }
}