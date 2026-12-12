namespace Socordia.CodeAnalysis.AST.Declarations;

// bitfield Flags { A = 0, B = 1 }
public class BitFieldDeclaration : Declaration
{
    public BitFieldDeclaration(string name, List<AstNode> members)
    {
        Properties.Set(nameof(Name), name);
        Children.Add(new Block(members));
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public IEnumerable<AstNode> Members => Children.First.Children;
}
