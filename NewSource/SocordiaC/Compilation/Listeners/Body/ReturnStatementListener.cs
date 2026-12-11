using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace SocordiaC.Compilation.Listeners.Body;

public class ReturnStatementListener : Listener<BodyCompilation, AstNode, ReturnStatement>
{
    protected override void ListenToNode(BodyCompilation context, ReturnStatement node)
    {
        var value = Utils.CreateValue(node.Value, context);
        context.Builder.Emit(new ReturnInst(value));
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, ReturnStatement node)
    {
        return false;
    }
}