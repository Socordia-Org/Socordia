namespace Socordia.CodeAnalysis.AST.Declarations;

// `unit_group mass of f64 { g; kg; t; }`: a type that stands for every unit in its list. The first unit is the base
// unit, and a value of any unit in the group is converted to it.
//
// A group written `... } prefixed` enables the prefix automation for its members: `kW` then names a unit of the power
// family without a declaration of its own.
public class UnitGroupDeclaration : Declaration
{
    public UnitGroupDeclaration(string name, string underlyingType, List<string> units, bool prefixed = false)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(UnderlyingType), underlyingType);
        Properties.Set(nameof(Units), units);
        Properties.Set(nameof(Prefixed), prefixed);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public string UnderlyingType => Properties.GetOrThrow<string>(nameof(UnderlyingType));
    public List<string> Units => Properties.GetOrThrow<List<string>>(nameof(Units));

    // Whether a prefix may be put on a member of this group.
    public bool Prefixed => Properties.GetOrThrow<bool>(nameof(Prefixed));

    public string BaseUnit => Units[0];
}
