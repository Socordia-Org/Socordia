namespace Socordia.CodeAnalysis.AST.Expressions;

// One argument of a call that names the parameter it binds to: `timeout: 5`. A positional argument is written without the
// name, and the name is kept as written so the compiler can match it to a parameter.
public sealed class NamedArgument : AstNode
{
    public NamedArgument(string name, AstNode value)
    {
        Properties.Set(nameof(Name), name);
        Children.Add(value);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public AstNode Value => Children.First;
}
