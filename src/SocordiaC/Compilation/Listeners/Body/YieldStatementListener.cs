using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace SocordiaC.Compilation.Listeners.Body;

public class YieldStatementListener : Listener<BodyCompilation, AstNode, YieldStatement>
{
    protected override void ListenToNode(BodyCompilation context, YieldStatement node)
    {
        if (context.Iterator is not { } iterator)
        {
            // A yield outside an iterator body (already reported by LanguageFeatureStage, or inside a lambda that
            // happens to be written there) must not produce IR for the enclosing method. Keep the block terminated.
            var returnType = RuntimeAsync.EffectiveReturnType(context.Method);
            context.Builder.Emit(returnType == PrimType.Void
                ? new ReturnInst()
                : new ReturnInst(context.Builder.CreateDefaultOf(returnType)));
            return;
        }

        if (node.IsBreak)
        {
            iterator.EmitYieldBreak(context);
            return;
        }

        var builder = context.Builder;
        Value value;
        if (node.Value is EmptyNode)
        {
            // LanguageFeatureStage reports the missing value; keep the code valid by yielding the default.
            value = builder.CreateDefaultOf(iterator.ElementType);
        }
        else
        {
            value = Utils.CreateValue(node.Value, context, expected: iterator.ElementType);
            if (value is Instruction { Block: null } instruction)
            {
                value = builder.Emit(instruction);
            }
        }

        if (value is Undef)
        {
            value = builder.CreateDefaultOf(iterator.ElementType);
            if (value is Instruction { Block: null } defaultInstruction)
            {
                value = builder.Emit(defaultInstruction);
            }
        }
        else if (value.ResultType != iterator.ElementType)
        {
            if (!ImplicitTypeCastTable.CanAssignTo(value.ResultType, iterator.ElementType))
            {
                node.AddError(
                    $"Cannot yield a value of type '{value.ResultType.Name}' from an iterator that produces '{iterator.ElementType.Name}'");
                value = builder.CreateDefaultOf(iterator.ElementType);
            }
            else
            {
                value = Utils.ConvertTo(value, iterator.ElementType, context);
            }

            if (value is Instruction { Block: null } converted)
            {
                value = builder.Emit(converted);
            }
        }

        iterator.EmitYieldReturn(context, value);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, YieldStatement node)
    {
        return false;
    }
}
