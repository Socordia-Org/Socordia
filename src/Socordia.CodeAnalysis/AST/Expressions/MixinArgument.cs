using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Expressions;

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
