namespace Socordia.CodeAnalysis.AST.Declarations;

// bitfield Flags { A = 0, B = 1 }
public class BitFieldDeclaration : Declaration
{
    public BitFieldDeclaration(string name, List<AstNode> members)
    {
        Properties.Set(nameof(Name), name);

        // The wrapper has no text of its own; it stands where its members stand.
        var first = members.FirstOrDefault()?.Span;
        var last = members.LastOrDefault()?.Span;

        Children.Add(new Block(members)
        {
            Span = first is { } start && last is { } end ? (start.Start, end.End) : null
        });
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public IEnumerable<AstNode> Members => Children.First.Children;
}
