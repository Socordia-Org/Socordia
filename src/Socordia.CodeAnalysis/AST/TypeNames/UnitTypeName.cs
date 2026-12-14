namespace Socordia.CodeAnalysis.AST.TypeNames;

public class UnitTypeName : TypeName
{
    // writtenUnit: the unit as written, before the canonical name Pascal-cases it. `kW` and `mW` would both be `KW` and
    // `MW` after the name is built, so the prefix automation reads the prefix off the written name.
    public UnitTypeName(SimpleTypeName unit, string? writtenUnit = null)
    {
        Children.Add(unit);
        Properties.Set(nameof(WrittenUnit), writtenUnit ?? unit.Name);
    }

    public SimpleTypeName Unit => (SimpleTypeName)Children[0];

    public string WrittenUnit => Properties.GetOrThrow<string>(nameof(WrittenUnit));
}