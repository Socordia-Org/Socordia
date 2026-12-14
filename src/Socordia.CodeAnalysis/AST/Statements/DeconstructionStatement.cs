namespace Socordia.CodeAnalysis.AST.Statements;

// `let (x, y) = p;` declares one name per value the instance hands out through its `Deconstruct` method, in
// declaration order - the counterpart of C#'s `var (x, y) = p;`. The names are children, so their positions are
// known the same way as the ones of a plain declaration; the initializer is the last child.
public class DeconstructionStatement : Declaration
{
    public DeconstructionStatement(List<Identifier> names, AstNode initializer, bool isMutable)
    {
        Children.Add(names);
        Children.Add(initializer);
        Properties.Set(nameof(IsMutable), isMutable);
    }

    public bool IsMutable => Properties.GetOrDefault<bool>(nameof(IsMutable));

    // The initializer stands last, and may itself be an identifier (`let (x, y) = point;`), so it is left out here.
    public List<Identifier> Names => [.. Children.Take(Children.Count - 1).OfType<Identifier>()];
    public AstNode Initializer => Children.Last;
}
