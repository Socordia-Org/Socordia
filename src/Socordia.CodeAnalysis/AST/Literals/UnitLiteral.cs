namespace Socordia.CodeAnalysis.AST.Literals;

public class UnitLiteral : AstNode
{
    // writtenUnit: the unit as written, before the canonical name Pascal-cases it. `kW` and `mW` would both be `KW` and
    // `MW` after the name is built, so the prefix automation reads the prefix off the written name.
    public UnitLiteral(AstNode value, string unit, string? writtenUnit = null)
    {
        Children.Add(value);
        Properties.Set(nameof(Unit), unit);
        Properties.Set(nameof(WrittenUnit), writtenUnit ?? unit);
    }

    public AstNode Value => Children[0];
    public string Unit => Properties.GetOrThrow<string>(nameof(Unit));

    public string WrittenUnit => Properties.GetOrThrow<string>(nameof(WrittenUnit));
}