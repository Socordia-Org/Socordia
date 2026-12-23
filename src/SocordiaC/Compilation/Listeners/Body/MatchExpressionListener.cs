using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.Compilation;

namespace SocordiaC.Compilation.Listeners.Body;

public class MatchExpressionListener : Listener<BodyCompilation, AstNode, MatchExpression>
{
    protected override void ListenToNode(BodyCompilation context, MatchExpression node)
    {
        var value = Utils.CreateValue(node, context);
        if (value is Instruction { Block: null } instruction)
        {
            context.Builder.Emit(instruction);
        }
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, MatchExpression node)
    {
        return false;
    }
}
