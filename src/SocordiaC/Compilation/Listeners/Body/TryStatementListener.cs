using Cilica.Analysis;
using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.Compilation;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation.Listeners.Body;

// `try { ... } catch (e: Type) { ... } finally { ... }`. The protected body and each catch handler are blocks of their
// own. A guard at the start of the protected block names the exception type and the handler, and the handler reads the
// caught exception from the guard. Every way out of the body, a handler or the finally block is a `leave`, so a
// finally block runs on the way out, also for a `return`.
public class TryStatementListener : Listener<BodyCompilation, AstNode, TryStatement>
{
    protected override void ListenToNode(BodyCompilation context, TryStatement node)
    {
        var hasFinally = node.FinallyBlock is { HasChildren: true };
        var catches = ResolveCatches(context, node);

        // A clause that was reported (an unknown or a wrong type) is still a clause, so it is not reported a second time
        // as a missing one.
        if (catches.Count == 0 && !hasFinally)
        {
            if (!node.Catches.Any())
            {
                node.AddError("A try needs a catch or a finally block");
            }

            // No region can be built, so the body is compiled as it stands and the errors above are all that is reported.
            BodyCompilation.ListenWithLocation(context, node.TryBlock);
            return;
        }

        var method = context.Builder.Method;
        var after = method.CreateBlock();
        after.SetName("try_after");

        var finallyHandler = hasFinally ? method.CreateBlock() : null;
        finallyHandler?.SetName("finally");

        var protectedBlock = method.CreateBlock();
        protectedBlock.SetName("try");

        // A finally guard sits in a block of its own in front of the catch guards, so the catch regions lie inside it.
        // Without a catch it also starts the protected block, which then holds the body.
        BasicBlock? outer = null;
        if (finallyHandler is not null && catches.Count > 0)
        {
            outer = method.CreateBlock();
            outer.SetName("try_outer");
            context.Builder.Block.SetBranch(outer);
            context.Builder.SetPosition(outer);
            context.Builder.Emit(new GuardInst(GuardKind.Finally, finallyHandler, null!, null!));
            outer.SetBranch(protectedBlock);
        }
        else
        {
            context.Builder.Block.SetBranch(protectedBlock);
        }

        context.Builder.SetPosition(protectedBlock);

        if (finallyHandler is not null && catches.Count == 0)
        {
            context.Builder.Emit(new GuardInst(GuardKind.Finally, finallyHandler, null!, null!));
        }

        // An iterator resumes after a yield inside the try through the region start of the try. The dispatch block
        // sits behind the guards and picks the block for the current state before the protected body begins.
        var iterator = context.Iterator;
        BasicBlock? dispatchBlock = null;
        BasicBlock? bodyStart = null;
        if (iterator is not null)
        {
            dispatchBlock = method.CreateBlock();
            dispatchBlock.SetName("try_dispatch");
            bodyStart = method.CreateBlock();
            bodyStart.SetName("try_body");
        }

        var handlers = new List<(GuardInst Guard, BasicBlock Block, BasicBlock? FilterBlock, CatchStatement Catch)>();
        foreach (var (catchStatement, type) in catches)
        {
            var handlerBlock = method.CreateBlock();
            handlerBlock.SetName("catch");

            BasicBlock? filterBlock = null;
            if (catchStatement.Filter is not null)
            {
                filterBlock = method.CreateBlock();
                filterBlock.SetName("catch_filter");
            }

            handlers.Add((context.Builder.Emit(new GuardInst(GuardKind.Catch, handlerBlock, type, filterBlock)),
                handlerBlock, filterBlock, catchStatement));
        }

        if (dispatchBlock is not null && bodyStart is not null)
        {
            protectedBlock.SetBranch(dispatchBlock);
            context.Builder.SetPosition(bodyStart);
        }

        // The body and the handlers leave their region to a join block. With a finally, that block lies inside the
        // finally region and leaves it itself, so the finally block runs before the code after the statement.
        // A finally without a catch needs no join block: the body leaves straight to the code after the statement.
        var needsJoin = finallyHandler is not null && catches.Count > 0;
        var join = needsJoin ? method.CreateBlock() : after;
        if (needsJoin)
        {
            join.SetName("try_join");
        }

        var exits = context.Try.Open(context.Scope, finallyHandler is not null,
            finallyHandler is not null && catches.Count > 0, catches.Count > 0);
        var frame = iterator?.OpenTryFrame(outer ?? protectedBlock, dispatchBlock!, bodyStart!);
        var joined = false;

        BodyCompilation.ListenWithLocation(context, node.TryBlock);
        if (!BodyCompilation.IsTerminated(context.Builder.Block))
        {
            context.Try.LeaveTo(context, join, exits: false);
            joined = true;
        }

        if (iterator is not null && frame is not null)
        {
            iterator.CloseTryFrame(frame);
        }

        // A filter resumes to every exit of its protected region, as the verifier expects. The exits are known only
        // after the body is compiled, so the filters are compiled before the handlers.
        if (handlers.Any(handler => handler.FilterBlock is not null))
        {
            var protectedRegion = new ProtectedRegionAnalysis(method).GetBlockRegion(protectedBlock);
            var filterExits = protectedRegion.GetExitBlocks()
                .Select(block => ((LeaveInst)block.Last).Target)
                .ToHashSet();

            foreach (var (guard, _, filterBlock, catchStatement) in handlers)
            {
                if (filterBlock is not null)
                {
                    CompileFilter(context, guard, filterBlock, catchStatement, filterExits);
                }
            }
        }

        foreach (var (guard, handlerBlock, _, catchStatement) in handlers)
        {
            joined |= CompileHandler(context, guard, handlerBlock, catchStatement, join);
        }

        if (finallyHandler is not null)
        {
            // The join block only exists when the body or a handler reaches its end. Without such a path it would have no
            // instruction at all, so it is left out of the method.
            if (needsJoin && joined)
            {
                context.Builder.SetPosition(join);
                context.Builder.Emit(new LeaveInst(after));
            }
            else if (needsJoin)
            {
                join.Remove();
            }

            if (joined)
            {
                exits.Add(after);
            }

            context.Builder.SetPosition(finallyHandler);
            if (iterator is not null)
            {
                // A suspension leaves the try so the iterator returns to its caller. The finally block runs on the way
                // out, but must not execute its body while the iterator is only suspending; the next MoveNext resumes
                // the body behind the try.
                var finallyBody = method.CreateBlock();
                finallyBody.SetName("finally_body");
                var finallyEnd = method.CreateBlock();
                finallyEnd.SetName("finally_end");
                var suspending = context.Builder.CreateFieldLoad(iterator.SuspendingField, iterator.MoveNextThis);
                var isSuspending = context.Builder.CreateNe(suspending, ConstInt.CreateI(0));
                context.Builder.Emit(new BranchInst(isSuspending, finallyEnd, finallyBody));

                context.Builder.SetPosition(finallyBody);
                context.Try.EnterHandler();
                BodyCompilation.ListenWithLocation(context, node.FinallyBlock!);
                context.Try.ExitHandler();
                if (!BodyCompilation.IsTerminated(context.Builder.Block))
                {
                    context.Builder.Block.SetBranch(finallyEnd);
                }

                context.Builder.SetPosition(finallyEnd);
                context.Builder.Emit(new ResumeInst(exits, null!));
            }
            else
            {
                context.Try.EnterHandler();
                BodyCompilation.ListenWithLocation(context, node.FinallyBlock!);
                context.Try.ExitHandler();
                context.Builder.Emit(new ResumeInst(exits, null!));
            }
        }

        var afterReached = finallyHandler is not null ? exits.Contains(after) : joined;
        context.Try.Close();

        // The return block of the whole statement is written when the outermost try is closed.
        if (!context.Try.IsInside)
        {
            context.Try.EmitReturnBlock(context);
        }

        context.Builder.SetPosition(after);

        // No path reaches the code after the statement, but the block still needs a terminator.
        if (!afterReached)
        {
            var returnType = RuntimeAsync.EffectiveReturnType(context.Method);
            context.Builder.Emit(returnType == PrimType.Void
                ? new ReturnInst()
                : new ReturnInst(context.Builder.CreateDefaultOf(returnType)));
        }
    }

    // The catch clauses whose type is an exception type. A clause with another type is reported and left out.
    private static List<(CatchStatement Catch, TypeDesc Type)> ResolveCatches(BodyCompilation context, TryStatement node)
    {
        var result = new List<(CatchStatement, TypeDesc)>();
        var exception = context.Driver.KnownTypes.ExceptionType!;
        var containing = context.Method.Definition.DeclaringType;

        var unfilteredTypes = new List<TypeDesc>();
        foreach (var catchStatement in node.Catches)
        {
            var name = new SimpleTypeName(catchStatement.ExceptionType.Name);
            var type = Utils.TryGetTypeFromNode(name, containing, catchStatement.ExceptionType,
                catchStatement.ExceptionType, context.Method.GenericParams);

            if (type is null)
            {
                catchStatement.ExceptionType.AddError($"Type '{catchStatement.ExceptionType.Name}' not found");
                continue;
            }

            if (type != exception && !ImplicitTypeCastTable.CanAssignTo(type, exception))
            {
                catchStatement.ExceptionType.AddError(
                    $"Only a type that derives from System.Exception can be caught, not '{type.Name}'");
                continue;
            }

            // An unfiltered earlier handler of the same or a base type already catches every exception of this type.
            // A filtered handler does not make a later one unreachable, since its filter may return false.
            if (unfilteredTypes.Any(earlier => type == earlier || ImplicitTypeCastTable.CanAssignTo(type, earlier)))
            {
                catchStatement.AddError("This catch clause is unreachable; an earlier catch clause already catches it");
                continue;
            }

            if (catchStatement.Filter is null)
            {
                unfilteredTypes.Add(type);
            }

            result.Add((catchStatement, type));
        }

        return result;
    }

    // Compiles the filter of a catch clause into its own block. A false result or an exception inside the filter lets
    // the runtime keep searching with the original exception.
    private static void CompileFilter(BodyCompilation context, GuardInst guard, BasicBlock filterBlock,
        CatchStatement catchStatement, IReadOnlySet<BasicBlock> exits)
    {
        context.Builder.SetPosition(filterBlock);

        // A CLR filter region has no catch type, so the filter checks the type itself before it touches the catch
        // variable. A non-matching exception returns false without evaluating the user expression.
        var typed = context.Builder.Emit(new CilIntrinsic.AsInstance(guard.CatchType!, guard));
        var matched = context.Builder.CreateNe(typed, ConstNull.Create());

        var matchBlock = context.Builder.Method.CreateBlock();
        matchBlock.SetName("catch_filter_match");
        var noMatchBlock = context.Builder.Method.CreateBlock();
        noMatchBlock.SetName("catch_filter_no_match");
        context.Builder.Emit(new BranchInst(matched, matchBlock, noMatchBlock));

        context.Builder.SetPosition(noMatchBlock);
        context.Builder.Emit(new ResumeInst(exits, ConstInt.Create(PrimType.Bool, 0)));

        context.Builder.SetPosition(matchBlock);
        var filterContext = context with { Scope = context.Scope.CreateChildScope() };
        var slot = context.Method.Body!.CreateVar(guard.CatchType, catchStatement.ExceptionValueName.Name);

        context.Builder.CreateStore(slot, typed);
        filterContext.Scope.Add(new VariableScopeItem
        {
            Slot = slot, Name = catchStatement.ExceptionValueName.Name, IsMutable = false
        });

        // The exception variable is part of the filter's scope, and a throw inside the filter must not be caught by
        // the try statement the filter belongs to.
        context.Try.EnterHandler();

        var filter = catchStatement.Filter!;
        var result = Utils.CreateValue(filter, filterContext);
        result.EnsureType<bool>(filter);

        if (result is Instruction { Block: null } instruction)
        {
            result = context.Builder.Emit(instruction);
        }

        // A non-bool filter has already been reported. A false result is still needed so the region stays valid.
        var filterResult = result.ResultType == PrimType.Bool ? result : ConstInt.Create(PrimType.Bool, 0);

        context.Try.ExitHandler();
        context.Builder.Emit(new ResumeInst(exits, filterResult));
    }

    // Compiles one handler. True when its end is reachable, so it leaves to the join block.
    private static bool CompileHandler(BodyCompilation context, GuardInst guard, BasicBlock handlerBlock,
        CatchStatement catchStatement, BasicBlock after)
    {
        context.Builder.SetPosition(handlerBlock);

        var handlerContext = context with { Scope = context.Scope.CreateChildScope() };
        var slot = context.Method.Body!.CreateVar(guard.CatchType, catchStatement.ExceptionValueName.Name);

        // The guard holds the exception that was caught.
        context.Builder.CreateStore(slot, guard);
        handlerContext.Scope.Add(new VariableScopeItem
        {
            Slot = slot, Name = catchStatement.ExceptionValueName.Name, IsMutable = false
        });

        context.Try.EnterCatch();
        BodyCompilation.ListenWithLocation(handlerContext, catchStatement.Body);
        context.Try.ExitCatch();

        if (BodyCompilation.IsTerminated(context.Builder.Block))
        {
            return false;
        }

        context.Try.LeaveTo(context, after, exits: false);
        return true;
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, TryStatement node) => false;
}
