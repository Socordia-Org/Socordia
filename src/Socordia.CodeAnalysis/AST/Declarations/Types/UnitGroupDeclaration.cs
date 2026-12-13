namespace Socordia.CodeAnalysis.AST.Declarations;

// `unit_group mass of f64 { g; kg; t; }`: a type that stands for every unit in its list. The first unit is the base
// unit, and a value of any unit in the group is converted to it.
public class UnitGroupDeclaration : Declaration
{
    public UnitGroupDeclaration(string name, string underlyingType, List<string> units)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(UnderlyingType), underlyingType);
        Properties.Set(nameof(Units), units);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public string UnderlyingType => Properties.GetOrThrow<string>(nameof(UnderlyingType));
    public List<string> Units => Properties.GetOrThrow<List<string>>(nameof(Units));

    public string BaseUnit => Units[0];
}
