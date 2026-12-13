namespace Socordia.CodeAnalysis.AST.Expressions;

// `Equality` or `Serialize(ignore_fields: true)` as written in an `includes` clause. The arguments decide what the
// mixin generates, so they are expressions: the expander evaluates them at compile time.
public sealed class MixinReference : AstNode
{
    public MixinReference(string name, List<MixinArgument>? arguments = null)
    {
        Properties.Set(nameof(Name), name);

        if (arguments is not null)
            Children.Add(arguments);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));

    public IEnumerable<MixinArgument> Arguments => Children.OfType<MixinArgument>();
}

// One argument of a mixin reference, optionally named: `ignore_fields: true`.
public sealed class MixinArgument : AstNode
{
    public MixinArgument(string? name, AstNode value)
    {
        Properties.Set(nameof(Name), name);
        Children.Add(value);
    }

    public string? Name => Properties.GetOrDefault<string?>(nameof(Name));

    public AstNode Value => Children[0];
}