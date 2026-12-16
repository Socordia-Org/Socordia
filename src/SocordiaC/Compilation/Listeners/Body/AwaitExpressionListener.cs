using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace SocordiaC.Compilation.Listeners.Body;

// A bare `await expression;` statement is an expression statement like a call: compile it for its instructions and
// leave the result unused.
public class AwaitExpressionListener : Listener<BodyCompilation, AstNode, AwaitExpression>
{
    protected override void ListenToNode(BodyCompilation context, AwaitExpression node)
    {
        Utils.CreateValue(node, context);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, AwaitExpression node)
    {
        return false;
    }
}
