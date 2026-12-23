using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace SocordiaC.Compilation.Listeners.Body;

public class MatchStatementListener : Listener<BodyCompilation, AstNode, MatchStatement>
{
    protected override void ListenToNode(BodyCompilation context, MatchStatement node)
    {
        Utils.CompileMatchStatement(node, context);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, MatchStatement node)
    {
        return false;
    }
}
