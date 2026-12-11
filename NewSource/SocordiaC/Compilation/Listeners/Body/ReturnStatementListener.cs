using Cilica.AsmIO;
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

        // `none` means "no value". It is valid only in a function that returns none.
        var returnsNone = context.Method.ReturnType.Kind == PrimType.Void.Kind;
        if (value is Undef && returnsNone)
        {
            context.Builder.Emit(new ReturnInst());
            return;
        }

        if (value is Undef)
        {
            node.AddError("Cannot return none from a function that returns a value");

            // Keep the block terminated so verification reports only the error above.
            context.Builder.Emit(new ReturnInst(context.Builder.CreateDefaultOf(context.Method.ReturnType)));
            return;
        }

        context.Builder.Emit(new ReturnInst(value));
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, ReturnStatement node)
    {
        return false;
    }
}