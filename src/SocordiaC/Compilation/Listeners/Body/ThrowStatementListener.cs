using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace SocordiaC.Compilation.Listeners.Body;

public class ThrowStatementListener : Listener<BodyCompilation, AstNode, ThrowStatement>
{
    protected override void ListenToNode(BodyCompilation context, ThrowStatement node)
    {
        var value = Utils.CreateValue(node.Expression, context);

        // A value that was already reported where it was read has no type to check here.
        if (value is Undef)
        {
            return;
        }

        // Any exception type can be thrown: System.Exception itself, a type of the runtime that derives from it, or a class
        // of the program with such a base. Everything else is reported, as in C#. A string is not wrapped any more;
        // write `throw Exception::new("message")`.
        var exceptionType = context.Driver.KnownTypes.ExceptionType!;

        if (value.ResultType != exceptionType && !ImplicitTypeCastTable.CanAssignTo(value.ResultType, exceptionType))
        {
            node.Expression.AddError(
                $"Only a type that derives from System.Exception can be thrown, not '{value.ResultType.Name}'");
            return;
        }

        // The value may have to be attached to the block before the throw reads it, as for a call.
        if (value is Instruction { Block: null } instruction)
        {
            value = context.Builder.Emit(instruction);
        }

        context.Try.CleanupForThrow(context);
        context.Builder.Emit(new ThrowInst(value));

        // A throw terminates its block. Following code gets its own block, which must end with a
        // return matching the method signature, since Cilica has no unreachable terminator.
        var next = context.Builder.Method.CreateBlock();
        context.Builder.SetPosition(next);
        var returnType = RuntimeAsync.EffectiveReturnType(context.Method);
        context.Builder.Emit(returnType == PrimType.Void
            ? new ReturnInst()
            : new ReturnInst(context.Builder.CreateDefaultOf(returnType)));
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, ThrowStatement node)
    {
        return false;
    }
}