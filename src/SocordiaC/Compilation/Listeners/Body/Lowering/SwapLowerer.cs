using MrKWatkins.Ast.Processing;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Compilation.Listeners.Body.Lowering;

// `a <-> b;` as a statement exchanges two assignable places through a temporary. A place is a variable, a field or an
// element, so the swap is written as three assignments that the existing assignment handling compiles.
public class SwapLowerer : Replacer<AstNode, BinaryOperatorExpression>
{
    protected override AstNode? ReplaceNode(BinaryOperatorExpression node)
    {
        if (node.Operator != "<->")
        {
            return node;
        }

        if (node.Parent is not Block)
        {
            node.AddError("Swap operator can only be used as statement");
            return node;
        }

        var tmpName = Utils.GenerateIdentifier();
        var tmp = new VariableStatement(tmpName, new NoTypeName(), AstCloner.Clone(node.Left), false);

        var left = new BinaryOperatorExpression("=", AstCloner.Clone(node.Left), AstCloner.Clone(node.Right));
        var right = new BinaryOperatorExpression("=", AstCloner.Clone(node.Right), new Identifier(tmpName));

        return new Block([tmp, left, right]);
    }
}
