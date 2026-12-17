namespace Socordia.CodeAnalysis.AST.Declarations;

// `delegate Name(parameters) -> type;`. The signature is the only child: it names the type and gives the parameters and
// the return type of its Invoke method.
public class DelegateDeclaration : Declaration
{
    public DelegateDeclaration(Signature signature)
    {
        Children.Add(signature);
    }

    public Signature Signature => (Signature)Children[0];
}
