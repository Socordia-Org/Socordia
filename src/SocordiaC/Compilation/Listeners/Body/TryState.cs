using Cilica.AsmIO;
using Cilica.IR;

namespace SocordiaC.Compilation.Listeners.Body;

// The try statements that are open at the current point of a body. Code inside a protected region, a catch handler or
// a finally block cannot jump or return out of it directly: it has to `leave`, and the finally blocks it passes have to
// know where the code goes on afterwards. This keeps the targets of those leaves.
public class TryState
{
    // One set of exit targets per open try statement, innermost last.
    private readonly List<HashSet<BasicBlock>> _frames = [];

    // The block every `return` inside a region leaves to, and the slot that carries the value there. They are made when
    // the first such return is compiled and closed when the outermost try statement ends.
    private BasicBlock? _returnBlock;
    private LocalSlot? _returnSlot;

    public bool IsInside => _frames.Count > 0;

    // The number of try statements that are open.
    public int Depth => _frames.Count;

    // Jumps to a block of a loop that began outside the open try statements. From deeper inside it has to leave the
    // regions in between; the finally blocks on the way then list the target as a place they continue to.
    public void JumpTo(BodyCompilation context, BasicBlock target, int loopDepth)
    {
        if (_frames.Count <= loopDepth)
        {
            context.Builder.SetBranch(target);
            return;
        }

        // Only the frames that were opened inside the loop know this target.
        for (var index = loopDepth; index < _frames.Count; index++)
        {
            _frames[index].Add(target);
        }

        // A leave out of a catch handler whose statement has a finally goes through a block of its own, as a return does.
        if (_inCatch > 0 && _hasFinally.Skip(loopDepth).Contains(true))
        {
            var step = context.Builder.Method.CreateBlock();
            step.SetName("try_leave");
            context.Builder.Emit(new LeaveInst(step));

            context.Builder.SetPosition(step);
        }

        context.Builder.Emit(new LeaveInst(target));
    }

    // Whether each open try statement has a finally block, in the same order as the frames.
    private readonly List<bool> _hasFinally = [];

    // How many catch handlers are being compiled. A return from one of them leaves in two steps.
    private int _inCatch;

    public void EnterCatch() => _inCatch++;

    public void ExitCatch() => _inCatch--;

    public HashSet<BasicBlock> Open(bool hasFinally)
    {
        var exits = new HashSet<BasicBlock>();
        _frames.Add(exits);
        _hasFinally.Add(hasFinally);

        return exits;
    }

    public void Close()
    {
        _frames.RemoveAt(_frames.Count - 1);
        _hasFinally.RemoveAt(_hasFinally.Count - 1);
    }

    // Leaves to the target. Every finally block on the way out lists the target as a place it may continue to.
    public void LeaveTo(BodyCompilation context, BasicBlock target, bool exits = true)
    {
        // A leave to a join block of the statement itself stays inside the finally region, so no finally lists it.
        if (exits)
        {
            foreach (var frame in _frames)
            {
                frame.Add(target);
            }
        }

        context.Builder.Emit(new LeaveInst(target));
    }

    // A `return` inside a region stores its value and leaves to the shared return block.
    public void Return(BodyCompilation context, Value? value, TypeDesc returnType)
    {
        _returnBlock ??= context.Builder.Method.CreateBlock();
        _returnBlock.SetName("try_return");

        if (value is not null)
        {
            _returnSlot ??= context.Method.Body!.CreateVar(returnType, Utils.GenerateIdentifier());
            context.Builder.CreateStore(_returnSlot, value);
        }

        // A leave out of a region that has a finally goes through a block of its own, which leaves the enclosing region in
        // turn. The finally block of the statement runs between the two, as the runtime expects. Without a finally the
        // leave goes straight to the return block.
        if (_frames.Count > 0 && _hasFinally.Contains(true) && _inCatch > 0)
        {
            var step = context.Builder.Method.CreateBlock();
            step.SetName("try_leave");
            LeaveTo(context, step, exits: false);

            context.Builder.SetPosition(step);
        }

        LeaveTo(context, _returnBlock);
    }

    // Writes the return block, once the outermost try statement is closed. Returns false when no return needed it.
    public bool EmitReturnBlock(BodyCompilation context)
    {
        if (_returnBlock is null)
        {
            return false;
        }

        context.Builder.SetPosition(_returnBlock);
        context.Builder.Emit(_returnSlot is null
            ? new ReturnInst()
            : new ReturnInst(context.Builder.CreateLoad(_returnSlot)));

        _returnBlock = null;
        _returnSlot = null;

        return true;
    }
}
