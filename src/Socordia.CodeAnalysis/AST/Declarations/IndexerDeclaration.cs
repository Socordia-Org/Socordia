using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.AST;

// func this(<index>) -> <type> { get { ... } set { ... } }: the indexer of a type, made of its accessors.
// Each accessor is its own function, so the compiler handles it like any other function body.
public class IndexerDeclaration : Declaration
{
    // The accessors are stored in order, getter first, so each one is found by its position.
    public IndexerDeclaration(FunctionDefinition? getter, FunctionDefinition? setter, bool getterHasSignature)
    {
        Properties.Set(nameof(GetterHasSignature), getterHasSignature);

        if (getter is not null)
        {
            Children.Add(getter);
        }

        if (setter is not null)
        {
            Children.Add(setter);
        }
    }

    public bool GetterHasSignature => Properties.GetOrDefault<bool>(nameof(GetterHasSignature));

    // Only the accessors that were written are children, so the setter is the last child only when a getter precedes it.
    public FunctionDefinition? Getter => GetterHasSignature ? (FunctionDefinition)Children[0] : null;
    public FunctionDefinition? Setter => Children.Count == (GetterHasSignature ? 2 : 1)
        ? (FunctionDefinition)Children.Last
        : null;
}
