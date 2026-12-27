namespace Socordia.CodeAnalysis.AST.Statements;

// `$rule(side, Type, …) { … }` in the body of a mixin: the side it applies to, the declared types, and the code the rule
// writes as text. It is an EmptyNode for every stage that does not know mixins, so the declaration compiles as it did
// when the parser skipped the placeholder.
public class MixinRule : EmptyNode
{
    public MixinRule(string side, IReadOnlyList<string> types, string code)
    {
        Properties.Set(nameof(Side), side);
        Properties.Set(nameof(Types), types.ToList());
        Properties.Set(nameof(Code), code);
    }

    public string Side => Properties.GetOrThrow<string>(nameof(Side));

    public IReadOnlyList<string> Types => Properties.GetOrThrow<List<string>>(nameof(Types));

    public string Code => Properties.GetOrThrow<string>(nameof(Code));
}
