namespace Socordia.CodeAnalysis.AST.Declarations;

public class FunctionDefinition : Declaration
{
    public FunctionDefinition(Signature signature, bool isExpressionBody, Block? body)
    {
        Children.Add(signature);

        // A declaration without a body (`virtual func Foo(): i32;`) has no block to add.
        if (body is not null)
            Children.Add(body);

        Properties.Set(nameof(IsExpressionBody), isExpressionBody);
    }

    public bool IsExpressionBody => Properties.GetOrDefault<bool>(nameof(IsExpressionBody));

    public Signature Signature => (Signature)Children[0];
    public Block? Body => Children.Count > 1 ? Children[1] as Block : null;

    // The text from the opening to the closing brace of the body. It is kept on the function rather than on the block,
    // because the block's own span decides which names are in scope at a position.
    public (int Start, int End)? BodySpan { get; set; }
}