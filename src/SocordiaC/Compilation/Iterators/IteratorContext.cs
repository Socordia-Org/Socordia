using Cilica.AsmIO;
using Cilica.IR;
using Cilica.IR.Utils;
using SocordiaC.Compilation.Listeners.Body;

namespace SocordiaC.Compilation.Iterators;

// One `try` statement inside an iterator body. The block that starts the protected region is also the entry into the
// try when MoveNext resumes after a yield inside it, and the dispatch block picks the resume block for the current
// state once the try is entered.
public sealed class IteratorTryFrame
{
    public required BasicBlock RegionStart { get; init; }
    public required BasicBlock DispatchBlock { get; init; }
    public required BasicBlock BodyStart { get; init; }
    public IteratorTryFrame? Parent { get; init; }
    public List<IteratorTryFrame> Children { get; } = [];
}

// The state of an iterator body while it is compiled into the MoveNext method of its state machine.
public sealed class IteratorContext
{
    public required FieldDesc StateField { get; init; }
    public required FieldDesc CurrentField { get; init; }
    public required FieldDesc SuspendingField { get; init; }
    public required FieldDesc DisposingField { get; init; }
    public required Value MoveNextThis { get; init; }
    public required TypeDesc ElementType { get; init; }

    private sealed record YieldInfo(BasicBlock Resume, IteratorTryFrame? Frame);

    // One block for each yield, entered by the dispatcher when MoveNext resumes at that yield.
    private readonly List<YieldInfo> _yields = [];
    private readonly List<IteratorTryFrame> _frames = [];

    private BasicBlock? _yieldReturnRoot;
    private BasicBlock? _yieldBreakRoot;
    private BasicBlock? _disposeRoot;

    public int YieldCount => _yields.Count;

    // The block the entry switch jumps to for each yield state (1..n). A yield inside a try re-enters the try through
    // its outermost region start, so the guards and the dispatch block run again; a yield outside a try resumes directly.
    public List<BasicBlock> EntryTargets()
    {
        var targets = new List<BasicBlock>(_yields.Count);
        foreach (var yield in _yields)
        {
            if (yield.Frame is not { } frame)
            {
                targets.Add(yield.Resume);
                continue;
            }

            while (frame.Parent is not null)
            {
                frame = frame.Parent;
            }

            targets.Add(frame.RegionStart);
        }

        return targets;
    }

    // Saves the live locals to state machine fields before the iterator suspends at a yield. Async iterators use this
    // instead of lifting locals into fields, because a managed byref to a field cannot survive an `await` suspension.
    public Action<IRBuilder>? SpillLocals { get; init; }

    private IteratorTryFrame? CurrentFrame => _frames.Count > 0 ? _frames[^1] : null;

    public IteratorTryFrame OpenTryFrame(BasicBlock regionStart, BasicBlock dispatchBlock, BasicBlock bodyStart)
    {
        var parent = CurrentFrame;
        var frame = new IteratorTryFrame
        {
            RegionStart = regionStart, DispatchBlock = dispatchBlock, BodyStart = bodyStart, Parent = parent
        };
        parent?.Children.Add(frame);
        _frames.Add(frame);
        return frame;
    }

    // Writes the dispatch switch of the try statement. States of yields that belong to this try continue at their resume
    // block, states of yields in a nested try enter that try through its region start, and every other state continues
    // where the protected body begins.
    public void CloseTryFrame(IteratorTryFrame frame)
    {
        var fallback = frame.BodyStart;
        var targets = new BasicBlock[_yields.Count + 1];
        Array.Fill(targets, fallback);
        for (var state = 1; state <= _yields.Count; state++)
        {
            var owner = _yields[state - 1].Frame;
            if (owner is null)
            {
                continue;
            }

            if (owner == frame)
            {
                targets[state] = _yields[state - 1].Resume;
                continue;
            }

            // Only frames nested inside this one can be reached from its dispatch block.
            var ancestor = owner.Parent;
            while (ancestor is not null && ancestor != frame)
            {
                ancestor = ancestor.Parent;
            }

            if (ancestor is not null)
            {
                var child = owner;
                while (child.Parent != frame)
                {
                    child = child.Parent!;
                }

                targets[state] = child.RegionStart;
            }
        }

        var dispatcher = new IRBuilder(frame.DispatchBlock);
        var stateLoad = dispatcher.CreateFieldLoad(StateField, MoveNextThis);
        var dispatch = new SwitchInst(stateLoad, fallback, targets);
        dispatcher.Emit(dispatch);

        _frames.RemoveAt(_frames.Count - 1);
    }

    // Suspends the iterator after it has produced the value.
    public void EmitYieldReturn(BodyCompilation context, Value value)
    {
        var builder = context.Builder;
        var resume = builder.Method.CreateBlock();
        var state = _yields.Count + 1;
        resume.SetName($"yield{state}");
        var frame = CurrentFrame;
        _yields.Add(new YieldInfo(resume, frame));

        SpillLocals?.Invoke(builder);
        builder.CreateFieldStore(CurrentField, MoveNextThis, value);
        builder.CreateFieldStore(StateField, MoveNextThis, ConstInt.CreateI(state));

        if (frame is not null)
        {
            // Leaving the try runs its finally blocks, which skip their bodies while the iterator is only suspending.
            builder.CreateFieldStore(SuspendingField, MoveNextThis, ConstInt.CreateI(1));
            context.Try.LeaveToRoot(context, GetYieldReturnRoot(context));
        }
        else
        {
            builder.Emit(new ReturnInst(ConstInt.CreateI(1)));
        }

        EmitResumePrologue(context, resume, frame);
    }

    // Ends the sequence for good. Any later MoveNext call returns false from the initial state.
    public void EmitYieldBreak(BodyCompilation context)
    {
        var builder = context.Builder;
        Listeners.Body.ScopeCleanup.EmitUntilRoot(context);
        builder.CreateFieldStore(StateField, MoveNextThis, ConstInt.CreateI(-1));

        if (CurrentFrame is not null)
        {
            // A yield break is a normal completion: the finally blocks it passes run their bodies.
            builder.CreateFieldStore(SuspendingField, MoveNextThis, ConstInt.CreateI(0));
            context.Try.LeaveToRoot(context, GetYieldBreakRoot(context));
        }
        else
        {
            builder.Emit(new ReturnInst(ConstInt.CreateI(0)));
        }
    }

    // Resuming at a yield first discards the state and returns from MoveNext when Dispose is running, which leaves the
    // try through its finally blocks; otherwise the body continues after the yield.
    private void EmitResumePrologue(BodyCompilation context, BasicBlock resume, IteratorTryFrame? frame)
    {
        var builder = context.Builder;
        var method = builder.Method;

        builder.SetPosition(resume);
        builder.CreateFieldStore(StateField, MoveNextThis, ConstInt.CreateI(-1));
        var disposing = builder.CreateFieldLoad(DisposingField, MoveNextThis);
        var condition = builder.CreateNe(disposing, ConstInt.CreateI(0));
        if (condition is Instruction { Block: null } conditionInstruction)
        {
            condition = builder.Emit(conditionInstruction);
        }

        var disposeBlock = method.CreateBlock();
        disposeBlock.SetName("yield_dispose");
        var continueBlock = method.CreateBlock();
        continueBlock.SetName("yield_continue");
        builder.Emit(new BranchInst(condition, disposeBlock, continueBlock));

        builder.SetPosition(disposeBlock);
        if (frame is not null)
        {
            context.Try.LeaveToRoot(context, GetDisposeRoot(context));
        }
        else
        {
            builder.CreateFieldStore(StateField, MoveNextThis, ConstInt.CreateI(-1));
            builder.Emit(new ReturnInst(ConstInt.CreateI(0)));
        }

        builder.SetPosition(continueBlock);
        builder.CreateFieldStore(SuspendingField, MoveNextThis, ConstInt.CreateI(0));
    }

    private BasicBlock GetYieldReturnRoot(BodyCompilation context) =>
        _yieldReturnRoot ??= CreateReturnRoot(context, "yield_return_root", success: true);

    private BasicBlock GetYieldBreakRoot(BodyCompilation context) =>
        _yieldBreakRoot ??= CreateReturnRoot(context, "yield_break_root", success: false);

    private BasicBlock GetDisposeRoot(BodyCompilation context) =>
        _disposeRoot ??= CreateReturnRoot(context, "yield_dispose_root", success: false);

    private BasicBlock CreateReturnRoot(BodyCompilation context, string name, bool success)
    {
        var method = context.Builder.Method;
        var block = method.CreateBlock();
        block.SetName(name);
        var builder = new IRBuilder(block);
        if (!success)
        {
            builder.CreateFieldStore(StateField, MoveNextThis, ConstInt.CreateI(-1));
        }

        builder.CreateFieldStore(SuspendingField, MoveNextThis, ConstInt.CreateI(0));
        builder.Emit(new ReturnInst(ConstInt.CreateI(success ? 1 : 0)));
        return block;
    }
}
