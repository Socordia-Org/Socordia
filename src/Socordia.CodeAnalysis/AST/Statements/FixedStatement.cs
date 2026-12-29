namespace Socordia.CodeAnalysis.AST.Statements;

// `fixed let p = numbers { ... }`: pins the array for the body and binds `p` to a pointer to its first element.
public class FixedStatement : AstNode
{
    public FixedStatement(string name, AstNode array, Block body)
    {
        Children.Add(array);
        Children.Add(body);
        Properties.Set(nameof(Name), name);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public AstNode Array => Children.First;
    public Block Body => (Block)Children.Last;
}
